use crate::access::Access;
use anyhow::{Context, Result, ensure};
use axum::Router;
use axum_server::{Handle, tls_rustls::RustlsConfig};
use base64::{Engine, engine::general_purpose::URL_SAFE_NO_PAD};
use serde::Deserialize;
use std::{
    net::{Ipv4Addr, TcpListener},
    path::PathBuf,
    process::Command,
    time::Duration,
};
use tokio::time::{sleep, timeout};

#[derive(Deserialize)]
struct Status {
    #[serde(rename = "BackendState")]
    state: String,
    #[serde(rename = "TailscaleIPs")]
    addresses: Option<Vec<String>>,
}

pub async fn address(mut start: bool) -> Result<Ipv4Addr> {
    loop {
        let status = timeout(
            Duration::from_secs(3),
            tokio::process::Command::new("tailscale")
                .args(["status", "--json", "--peers=false"])
                .kill_on_drop(true)
                .output(),
        )
        .await??;
        let status: Status = serde_json::from_slice(&status.stdout)?;
        if start && status.state == "Stopped" {
            start = false;
            timeout(
                Duration::from_secs(10),
                tokio::process::Command::new("tailscale")
                    .arg("up")
                    .kill_on_drop(true)
                    .output(),
            )
            .await??;
            continue;
        }
        ensure!(status.state == "Running", "Connect to Tailscale first.");
        return status
            .addresses
            .into_iter()
            .flatten()
            .filter_map(|ip| ip.parse::<Ipv4Addr>().ok())
            .find(is_tailnet)
            .context("No Tailscale IPv4 address.");
    }
}

pub struct Authority {
    ip: Ipv4Addr,
    key: PathBuf,
    cert: PathBuf,
    pub pin: String,
}

fn openssl() -> Command {
    let mut cmd = Command::new("openssl");
    cmd.args([
        "req",
        "-x509",
        "-newkey",
        "ec",
        "-pkeyopt",
        "ec_paramgen_curve:prime256v1",
        "-nodes",
        "-days",
        "365",
    ]);
    cmd
}

impl Authority {
    pub fn load(access: &Access, ip: Ipv4Addr) -> Result<Self> {
        let _lock = access.lock()?;
        let key = access.0.join(format!("{ip}.key"));
        let cert = key.with_extension("key.crt");
        if !cert.try_exists()? {
            let out = openssl()
                .args([
                    "-subj",
                    "/CN=Agent Remote",
                    "-addext",
                    "basicConstraints=critical,CA:TRUE",
                    "-keyout",
                ])
                .arg(&key)
                .arg("-out")
                .arg(&cert)
                .output()?;
            ensure!(
                out.status.success(),
                "Could not create the Tailscale authority. Check OpenSSL 3."
            )
        }
        let out = Command::new("openssl")
            .args(["x509", "-in"])
            .arg(&cert)
            .args(["-checkend", "0", "-noout"])
            .output()?;
        ensure!(
            out.status.success(),
            "Renew {} and pair again.",
            cert.display()
        );
        let out = Command::new("openssl")
            .args(["x509", "-in"])
            .arg(&cert)
            .args(["-outform", "DER"])
            .output()?;
        ensure!(out.status.success(), "Cannot read the host certificate.");
        Ok(Self {
            ip,
            key,
            cert,
            pin: URL_SAFE_NO_PAD.encode(out.stdout),
        })
    }

    pub async fn serve(
        &self,
        port: u16,
        app: Router,
    ) -> Result<(u16, Handle<std::net::SocketAddr>)> {
        let output = openssl()
            .arg("-CA")
            .arg(&self.cert)
            .arg("-CAkey")
            .arg(&self.key)
            .args([
                "-subj",
                "/CN=Agent Remote Host",
                "-addext",
                &format!("subjectAltName=IP:{}", self.ip),
                "-addext",
                "basicConstraints=critical,CA:FALSE",
                "-addext",
                "extendedKeyUsage=serverAuth",
                "-keyout",
                "-",
                "-out",
                "-",
            ])
            .output()?;
        ensure!(
            output.status.success(),
            "Could not issue the host certificate."
        );
        let pem = String::from_utf8(output.stdout)?;
        let split = pem
            .find("-----BEGIN CERTIFICATE-----")
            .context("Missing host certificate")?;
        let tls = RustlsConfig::from_pem(
            pem.as_bytes()[split..].to_vec(),
            pem.as_bytes()[..split].to_vec(),
        )
        .await?;
        let socket = TcpListener::bind((self.ip, port))?;
        socket.set_nonblocking(true)?;
        let port = socket.local_addr()?.port();
        let handle = Handle::new();
        let server = axum_server::from_tcp_rustls(socket, tls)?.handle(handle.clone());
        tokio::spawn(async move {
            if let Err(e) = server.serve(app.into_make_service()).await {
                eprintln!("HTTPS: {e}");
            }
        });
        Ok((port, handle))
    }
}

fn is_tailnet(ip: &Ipv4Addr) -> bool {
    ip.octets()[0] == 100 && (64..128).contains(&ip.octets()[1])
}

fn addresses() -> impl Iterator<Item = Ipv4Addr> {
    if_addrs::get_if_addrs()
        .unwrap_or_default()
        .into_iter()
        .filter_map(|i| match i.ip() {
            std::net::IpAddr::V4(ip) if is_tailnet(&ip) => Some(ip),
            _ => None,
        })
}

async fn connected(access: &Access, app: Router, start: bool) -> Result<()> {
    let ip = address(start).await?;
    let ca = Authority::load(access, ip)?;
    let (_, server) = ca.serve(4189, app).await?;
    println!("Private HTTPS ready on Tailscale");
    while addresses().any(|addr| addr == ip) {
        sleep(Duration::from_secs(5)).await;
    }
    server.shutdown();
    Ok(())
}

pub async fn listen(access: Access, app: Router) {
    let mut start = true;
    let mut last = String::new();
    loop {
        if start || addresses().next().is_some() {
            match connected(&access, app.clone(), start).await {
                Ok(()) => last.clear(),
                Err(e) if e.to_string() != last => {
                    last = e.to_string();
                    eprintln!("{last}");
                }
                _ => {}
            }
        }
        start = false;
        sleep(Duration::from_secs(5)).await;
    }
}
