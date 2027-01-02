mod access;
mod mock;
mod push;
mod server;
mod service;
mod tailscale;
mod voice;
use access::Access;
use anyhow::{Context, Result, bail};
use std::{env, process::ExitCode};

#[tokio::main(worker_threads = 2)]
async fn main() -> Result<ExitCode> {
    const USAGE: &str = "Use agent start [--tailscale], stop, status, pair [--tailscale|revoke], serve, voice [thread-id] or mock.";
    let args: Vec<_> = env::args().skip(1).collect();
    let command = args.first().map(String::as_str);
    if matches!(command, Some("--help" | "-h")) {
        println!("{USAGE}\n{}", agent_plugins::USAGE);
        return Ok(ExitCode::SUCCESS);
    }
    let home = env::home_dir().context("Missing home directory.")?;
    if command == Some("plugin") {
        agent_plugins::manage(&home, &args[1..]).await?;
        return Ok(ExitCode::SUCCESS);
    }
    let option = match args.as_slice() {
        [] | [_] => None,
        [_, value] => Some(value.as_str()),
        _ => bail!(USAGE),
    };
    match (command, option) {
        (Some("pair"), None | Some("--tailscale" | "revoke")) => {
            service::print_link(&Access::new(&home)?, option).await
        }
        (Some(action @ ("start" | "stop" | "status")), None) => {
            return service::manage(&home, action, false);
        }
        (Some("start"), Some("--tailscale")) => return service::manage(&home, "start", true),
        (Some("voice"), thread) => voice::cli(home, thread).await,
        (Some("mock"), None) => mock::run().await,
        (None | Some("serve"), None) => service::serve(home, false).await,
        (Some("--tailscale"), None) | (Some("serve"), Some("--tailscale")) => {
            service::serve(home, true).await
        }
        _ => bail!(USAGE),
    }?;
    Ok(ExitCode::SUCCESS)
}
