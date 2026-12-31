use agent_engine::Storage;
use agent_sessions::server::{Host, router};
use anyhow::{Context, Result, ensure};
use axum_server::tls_rustls::RustlsConfig;
use base64::{Engine, engine::general_purpose::STANDARD};
use serde::{Deserialize, Serialize};
use std::{fs::File, net::SocketAddr, sync::Arc};
use tokio_rustls::rustls::{
    ServerConfig,
    pki_types::{CertificateDer, PrivatePkcs8KeyDer},
};

const FILE: &str = "delegate.json";

#[derive(Serialize, Deserialize)]
struct Pairing {
    address: SocketAddr,
    certificate: String,
    key: String,
    token: String,
}

fn settings() -> Result<(Storage, File)> {
    let store = Storage::new(&std::env::home_dir().context("Missing home directory.")?)?;
    let lock = File::options()
        .create(true)
        .append(true)
        .open(store.dir.join("delegate.lock"))?;
    lock.try_lock()
        .context("Stop agent-run serve before changing pairing.")?;
    Ok((store, lock))
}

pub fn pair(address: SocketAddr) -> Result<()> {
    ensure!(
        address.port() != 0 && !address.ip().is_unspecified() && !address.ip().is_multicast(),
        "Choose a specific private host address and port."
    );
    let (store, _lock) = settings()?;
    let identity = rcgen::generate_simple_self_signed(vec![address.ip().to_string()])?;
    let secret = rand::random::<[u8; 32]>();
    let pairing = Pairing {
        address,
        certificate: STANDARD.encode(identity.cert.der()),
        key: STANDARD.encode(identity.signing_key.serialize_der()),
        token: STANDARD.encode(secret),
    };
    store.write(FILE, &pairing)?;
    println!("{} {} {}", address, pairing.certificate, pairing.token);
    Ok(())
}

pub async fn serve() -> Result<()> {
    let (store, _lock) = settings()?;
    let pairing: Pairing = serde_json::from_reader(
        File::open(store.dir.join(FILE)).context("Run agent-run pair IP:PORT first.")?,
    )?;
    let provider = tokio_rustls::rustls::crypto::aws_lc_rs::default_provider();
    let mut tls = ServerConfig::builder_with_provider(Arc::new(provider))
        .with_safe_default_protocol_versions()?
        .with_no_client_auth()
        .with_single_cert(
            vec![CertificateDer::from(STANDARD.decode(pairing.certificate)?)],
            PrivatePkcs8KeyDer::from(STANDARD.decode(pairing.key)?).into(),
        )?;
    tls.alpn_protocols = vec![b"h2".to_vec(), b"http/1.1".to_vec()];
    let home = std::env::home_dir().context("Missing home directory.")?;
    let host = Host::native(home, &pairing.token)?;
    let config = RustlsConfig::from_config(Arc::new(tls));
    let server = axum_server::bind_rustls(pairing.address, config)
        .serve(router(host.clone(), None).into_make_service());
    tokio::select! {
        _ = host.engine.clone().run() => Ok(()),
        result = server => result.map_err(Into::into),
        result = tokio::signal::ctrl_c() => result.map_err(Into::into),
    }
}
