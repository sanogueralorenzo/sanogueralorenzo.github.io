mod access;
mod claude;
mod codex;
mod config;
mod delivery;
mod dictation;
mod home;
mod mock;
mod queue;
mod server;
mod sessions;
mod sharing;
mod tailnet;
mod turn;
mod updates;

use access::Access;
use anyhow::{Context, Result, bail, ensure};
use config::Config;
use sessions::Host;
use std::{
    env,
    path::PathBuf,
    process::Command,
    time::{SystemTime, UNIX_EPOCH},
};

const LOCAL_ADDR: &str = "127.0.0.1:4190";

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

fn web() -> PathBuf {
    let path = "shared/build/dist/wasmJs/productionExecutable";
    for base in [env::current_exe(), env::current_dir()]
        .into_iter()
        .flatten()
    {
        if let Some(root) = base
            .ancestors()
            .find(|p| p.join("host/Cargo.toml").is_file() && p.join("shared").is_dir())
        {
            return root.join(path);
        }
    }
    PathBuf::from(path)
}

fn mac(access: Access, action: &str, tailscale: bool) -> Result<()> {
    let label = "com.sanogueralorenzo.agentremote.host";
    let mut launch = Command::new("launchctl");
    match action {
        "start" => {
            launch
                .args(["submit", "-l", label, "-e"])
                .arg(access.0.join("host.log"))
                .args(["--", "/usr/bin/env"])
                .arg(format!("PATH={}", env::var("PATH")?))
                .arg(env::current_exe()?);
            if tailscale {
                launch.arg("--tailscale");
            }
        }
        "stop" => {
            launch.args(["remove", label]);
        }
        "status" => {
            launch.args(["list", label]);
        }
        _ => bail!("Use mac start, stop or status."),
    }
    ensure!(launch.status()?.success(), "launchctl failed.");
    Ok(())
}

#[tokio::main(worker_threads = 2)]
async fn main() -> Result<()> {
    let args: Vec<_> = env::args().skip(1).collect();
    let tailscale = args.iter().any(|s| s == "--tailscale");
    let target = args.get(1).map(String::as_str);
    let home = env::home_dir().context("Missing home directory.")?;
    match args.first().map(String::as_str) {
        Some("pair") => Access::new(&home)?.print_link(target).await,
        Some("mac") => mac(Access::new(&home)?, target.unwrap_or_default(), tailscale),
        Some("mock") => mock::run(tailscale).await,
        None | Some("--tailscale") | Some("serve") => {
            let host = Host::new(Config::load(home, false)?, None)?;
            tokio::spawn(sharing::expire(host.access.0.clone()));
            let app = server::router(host.clone(), None);
            let listener = tokio::net::TcpListener::bind(LOCAL_ADDR).await?;
            if tailscale {
                tokio::spawn(tailnet::listen(Access(host.access.0.clone()), app.clone()));
            }
            println!("Agent Remote listening at http://{LOCAL_ADDR}");
            axum::serve(listener, app).await?;
            Ok(())
        }
        _ => bail!("Use agent-remote [--tailscale], pair, mac or mock."),
    }
}
