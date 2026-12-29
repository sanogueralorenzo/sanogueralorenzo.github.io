mod access;
mod claude;
mod codex;
mod config;
mod delivery;
mod feed;
mod mock;
mod pins;
mod push;
mod queue;
mod server;
mod service;
mod sessions;
mod sharing;
mod tailscale;
mod turn;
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
    const USAGE: &str = "Use agent start [--tailscale], stop, status, pair [--tailscale|revoke], serve, voice [thread-id] or mock.";
    let args: Vec<_> = env::args().skip(1).collect();
    let command = args.first().map(String::as_str);
    if matches!(command, Some("--help" | "-h")) {
        println!("{USAGE}");
        return Ok(());
    }
    let option = match args.as_slice() {
        [] | [_] => None,
        [_, value] => Some(value.as_str()),
        _ => bail!(USAGE),
    };
    let home = env::home_dir().context("Missing home directory.")?;
    match (command, option) {
        (Some("pair"), None | Some("--tailscale" | "revoke")) => {
            Access::new(&home)?.print_link(option).await
        }
        (Some(action @ ("start" | "stop" | "status")), None) => {
            service::manage(&home, action, false)
        }
        (Some("start"), Some("--tailscale")) => service::manage(&home, "start", true),
        (Some("voice"), thread) => voice::cli(home, thread).await,
        (Some("mock"), None) => mock::run().await,
        (None | Some("serve"), None) => service::serve(home, false).await,
        (Some("--tailscale"), None) | (Some("serve"), Some("--tailscale")) => {
            service::serve(home, true).await
        }
        _ => bail!(USAGE),
    }
}
