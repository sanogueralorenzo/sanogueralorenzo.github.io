use crate::task::{self, Request};
use agent_engine::Storage;
use anyhow::{Context, Result, ensure};
use base64::{Engine, engine::general_purpose::STANDARD};
use futures_util::{SinkExt, StreamExt};
use serde::{Deserialize, Serialize};
use std::{fs::File, net::SocketAddr, sync::Arc, time::Duration};
use subtle::ConstantTimeEq;
use tokio::{
    net::{TcpListener, TcpStream},
    sync::watch,
    task::JoinSet,
    time::timeout,
};
use tokio_rustls::{
    TlsAcceptor,
    rustls::{
        ServerConfig,
        pki_types::{CertificateDer, PrivatePkcs8KeyDer},
    },
};
use tokio_tungstenite::{
    accept_async_with_config,
    tungstenite::{Message, protocol::WebSocketConfig},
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
    let mut secret = [0u8; 32];
    getrandom::fill(&mut secret).map_err(|_| anyhow::anyhow!("Random generator unavailable."))?;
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
    let tls = ServerConfig::builder_with_provider(Arc::new(
        tokio_rustls::rustls::crypto::aws_lc_rs::default_provider(),
    ))
    .with_safe_default_protocol_versions()?
    .with_no_client_auth()
    .with_single_cert(
        vec![CertificateDer::from(STANDARD.decode(pairing.certificate)?)],
        PrivatePkcs8KeyDer::from(STANDARD.decode(pairing.key)?).into(),
    )?;
    let acceptor = TlsAcceptor::from(Arc::new(tls));
    let listener = TcpListener::bind(pairing.address).await?;
    eprintln!("Agent listening on {} · Ctrl+C to stop", pairing.address);
    let (stop, closing) = watch::channel(());
    let mut clients = JoinSet::new();
    loop {
        tokio::select! {
            _ = tokio::signal::ctrl_c() => break,
            _ = clients.join_next(), if !clients.is_empty() => {},
            incoming = listener.accept() => {
                let (socket, _) = incoming?;
                if clients.len() < 8 {
                    clients.spawn(client(socket, acceptor.clone(), pairing.token.clone(), closing.clone()));
                }
            }
        }
    }
    stop.send_replace(());
    while clients.join_next().await.is_some() {}
    Ok(())
}

async fn client(
    socket: TcpStream,
    tls: TlsAcceptor,
    token: String,
    mut closing: watch::Receiver<()>,
) -> Result<()> {
    let mut ws = timeout(Duration::from_secs(10), async {
        let stream = tls.accept(socket).await?;
        let cfg = WebSocketConfig::default()
            .max_message_size(Some(160_000))
            .max_frame_size(Some(160_000));
        let mut ws = accept_async_with_config(stream, Some(cfg)).await?;
        let auth = ws.next().await.context("Disconnected")??.into_text()?;
        ensure!(
            bool::from(token.as_bytes().ct_eq(auth.as_bytes())),
            "Invalid pairing."
        );
        ws.send(Message::text("ready")).await?;
        Ok::<_, anyhow::Error>(ws)
    })
    .await??;
    let frame = tokio::select! {
        _ = closing.changed() => return Ok(()),
        value = timeout(Duration::from_secs(15), ws.next()) => value?.context("Disconnected")??
    };
    let request: Request = serde_json::from_str(frame.to_text()?)?;
    let mut job = task::start(request.prompt);
    let idle = tokio::time::sleep(Duration::from_secs(50));
    tokio::pin!(idle);
    loop {
        tokio::select! {
            _ = closing.changed() => break,
            _ = &mut idle => break,
            frame = ws.next() => {
                let Some(Ok(message)) = frame else { break };
                idle.as_mut().reset(tokio::time::Instant::now() + Duration::from_secs(50));
                match message {
                    Message::Text(text) => {
                        let Ok(action) = serde_json::from_str(&text) else { break };
                        if job.actions.try_send(action).is_err() { break }
                    }
                    Message::Ping(_) | Message::Pong(_) => {},
                    _ => break,
                }
            }
            event = job.events.recv() => {
                let Some(event) = event else { break };
                let Ok(text) = serde_json::to_string(&event) else { break };
                let write = ws.send(Message::text(text));
                if !matches!(timeout(Duration::from_secs(5), write).await, Ok(Ok(()))) { break }
            }
        }
    }
    drop(job.actions);
    drop(job.events);
    job.worker.await?;
    let _ = timeout(Duration::from_secs(1), ws.close(None)).await;
    Ok(())
}
