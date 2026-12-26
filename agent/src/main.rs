mod access;
mod claude;
mod codex;
mod config;
mod delivery;
mod dictation;
mod feed;
mod mock;
mod pins;
mod push;
mod queue;
mod server;
mod service;
mod sessions;
mod sharing;
mod turn;
mod updates;
mod voice;

use access::Access;
use anyhow::{Context, Result, bail};
use config::Config;
use sessions::Host;
use std::{
    env,
    time::{SystemTime, UNIX_EPOCH},
};

fn now() -> u64 {
    SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .unwrap_or_default()
        .as_millis() as u64
}

#[derive(Debug)]
struct Missing(&'static str);
impl std::fmt::Display for Missing {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        f.write_str(self.0)
    }
}
impl std::error::Error for Missing {}

#[tokio::main(worker_threads = 2)]
async fn main() -> Result<()> {
    let args: Vec<_> = env::args().skip(1).collect();
    let tailscale = args.iter().any(|s| s == "--tailscale");
    let target = args.get(1).map(String::as_str);
    const USAGE: &str = "Use agent start [--tailscale], stop, status, pair [--tailscale|revoke], serve, voice [thread-id] or mock.";
    if matches!(args.first().map(String::as_str), Some("--help" | "-h")) {
        println!("{USAGE}");
        return Ok(());
    }
    if args.len() > 2
        || target.is_some()
            && args[0] != "voice"
            && !(matches!(args[0].as_str(), "serve" | "start" | "pair") && tailscale
                || args[0] == "pair" && target == Some("revoke"))
    {
        bail!(USAGE)
    }
    let home = env::home_dir().context("Missing home directory.")?;
    match args.first().map(String::as_str) {
        Some("pair") => Access::new(&home)?.print_link(target).await,
        Some("start" | "stop" | "status") => service::manage(&home, &args),
        Some("voice") => voice::cli(home, target).await,
        Some("mock") => mock::run().await,
        None | Some("--tailscale") | Some("serve") => {
            let host = Host::new(Config::load(home, false)?, None)?;
            tokio::spawn(sharing::expire(host.access.0.clone()));
            let app = server::router(host.clone(), None);
            let listener = tokio::net::TcpListener::bind("127.0.0.1:4188").await?;
            let mut _serve = if tailscale {
                Some(service::tailscale().await?)
            } else {
                None
            };
            let _lock = service::claim(&host.access)?;
            host.run();
            println!("Agent listening at http://127.0.0.1:4188");
            let mut term =
                tokio::signal::unix::signal(tokio::signal::unix::SignalKind::terminate())?;
            tokio::select! {
               result=axum::serve(listener,app)=>result?,
               _=term.recv()=>{},
               _=tokio::signal::ctrl_c()=>{},
               _=async {if let Some(child)=&mut _serve {let _=child.wait().await;}else{std::future::pending::<()>().await}}=>bail!("Tailscale Serve ended. Check that HTTPS is enabled."),
            }
            Ok(())
        }
        _ => bail!(USAGE),
    }
}
