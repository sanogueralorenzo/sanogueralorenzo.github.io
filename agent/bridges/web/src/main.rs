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

const ON_THREAD_CREATED: Option<fn(agent_engine::ThreadCreated)> =
    Some(agent_thread_naming::on_thread_created);

#[tokio::main(worker_threads = 2)]
async fn main() -> Result<ExitCode> {
    const USAGE: &str = "Use agent start [--tailscale], stop, status, pair [--tailscale|revoke], serve, voice [thread-id] or mock.";
    let args: Vec<_> = env::args().skip(1).collect();
    let command = args.first().map(String::as_str);
    if matches!(command, Some("--help" | "-h")) {
        println!("{USAGE}");
        return Ok(ExitCode::SUCCESS);
    }
    let option = match args.as_slice() {
        [] | [_] => None,
        [_, value] => Some(value.as_str()),
        _ => bail!(USAGE),
    };
    let home = env::home_dir().context("Missing home directory.")?;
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
