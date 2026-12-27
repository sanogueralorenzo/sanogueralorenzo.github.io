use crate::{Access, Config, Host, server, sharing};
use anyhow::{Context, Result, bail, ensure};
use rustix::process::{Pid, Signal, kill_process, kill_process_group, test_kill_process_group};
use std::{
    env,
    fs::File,
    io::{Read, Write},
    os::unix::{fs::OpenOptionsExt, process::CommandExt},
    path::{Path, PathBuf},
    process::{Command, Stdio},
    time::Duration,
};
use tokio::{
    process::Command as AsyncCommand,
    signal::unix::{SignalKind, signal},
};

fn lock(access: &Access) -> Result<File> {
    Ok(File::options()
        .create(true)
        .truncate(false)
        .mode(0o600)
        .read(true)
        .write(true)
        .open(access.0.join("host.lock"))?)
}

fn claim(access: &Access) -> Result<File> {
    let mut file = lock(access)?;
    file.try_lock().context("Agent is already running.")?;
    file.set_len(0)?;
    write!(file, "{}", std::process::id())?;
    Ok(file)
}

fn running(access: &Access) -> Result<Option<u32>> {
    let mut file = lock(access)?;
    match file.try_lock() {
        Ok(()) => Ok(None),
        Err(std::fs::TryLockError::WouldBlock) => {
            let mut s = String::new();
            file.read_to_string(&mut s)?;
            Ok(Some(s.parse().context("Agent is starting.")?))
        }
        Err(e) => Err(e.into()),
    }
}

pub fn manage(home: &Path, args: &[String]) -> Result<()> {
    let access = Access::new(home)?;
    let pid = running(&access)?;
    match (args[0].as_str(), pid) {
        ("start", None) => {
            let path = access.0.join("host.log");
            let log = File::options()
                .create(true)
                .append(true)
                .mode(0o600)
                .open(&path)?;
            let mut child = Command::new(env::current_exe()?)
                .arg("serve")
                .args(&args[1..])
                .process_group(0)
                .stdin(Stdio::null())
                .stdout(log.try_clone()?)
                .stderr(log)
                .spawn()?;
            for _ in 0..100 {
                if child.try_wait()?.is_some() {
                    break;
                }
                if running(&access)? == Some(child.id()) {
                    println!(
                        "Agent started. Run agent pair{}.",
                        if args.len() > 1 { " --tailscale" } else { "" }
                    );
                    return Ok(());
                }
                std::thread::sleep(Duration::from_millis(80));
            }
            let _ = child.kill();
            let _ = child.wait();
            bail!("Agent could not start. Check {}", path.display())
        }
        ("stop", Some(pid)) => {
            let pid = Pid::from_raw(i32::try_from(pid)?)
                .filter(|p| !p.is_init())
                .context("Invalid Agent PID.")?;
            kill_process(pid, Signal::TERM).context("Could not stop Agent.")?;
            for _ in 0..100 {
                if running(&access)?.is_none() {
                    println!("Agent stopped.");
                    return Ok(());
                }
                std::thread::sleep(Duration::from_millis(50));
            }
            bail!("Agent is still stopping.")
        }
        ("start", Some(_)) if args.len() > 1 => {
            bail!("Stop Agent before changing network settings.")
        }
        (_, Some(pid)) => println!("Agent is running on http://127.0.0.1:4188 (PID {pid})."),
        (_, None) => println!("Agent is stopped."),
    }
    Ok(())
}

pub async fn address() -> Result<String> {
    let output = AsyncCommand::new("tailscale")
        .args(["status", "--json", "--peers=false"])
        .output()
        .await?;
    #[derive(serde::Deserialize)]
    #[serde(rename_all = "PascalCase")]
    struct Status {
        backend_state: String,
        #[serde(rename = "Self")]
        device: Option<Device>,
        cert_domains: Option<Vec<String>>,
    }
    #[derive(serde::Deserialize)]
    struct Device {
        #[serde(rename = "DNSName")]
        dns_name: String,
    }
    let status: Status = serde_json::from_slice(&output.stdout)?;
    ensure!(
        status.backend_state == "Running",
        "Connect to Tailscale first."
    );
    let dns = status
        .device
        .as_ref()
        .map(|d| d.dns_name.as_str())
        .context("Enable MagicDNS and HTTPS in Tailscale.")?
        .trim_end_matches('.');
    ensure!(
        !dns.is_empty()
            && status
                .cert_domains
                .is_some_and(|domains| domains.iter().any(|v| v == dns)),
        "Enable MagicDNS and HTTPS on this tailnet first."
    );
    Ok(format!("https://{dns}"))
}

pub async fn serve(home: PathBuf, tailscale: bool) -> Result<()> {
    let host = Host::new(Config::load(home, false)?, None)?;
    tokio::spawn(sharing::expire(host.access.0.clone()));
    let app = server::router(host.clone(), None);
    let listener = tokio::net::TcpListener::bind("127.0.0.1:4188").await?;
    let mut term = signal(SignalKind::terminate())?;
    let mut interrupt = signal(SignalKind::interrupt())?;
    let mut proxy = if tailscale {
        Some(start_proxy().await?)
    } else {
        None
    };
    let _lock = claim(&host.access)?;
    host.run();
    println!("Agent listening at http://127.0.0.1:4188");
    let stopped = async {
        match &mut proxy {
            Some(proxy) => {
                let _ = proxy.child.wait().await;
            }
            None => std::future::pending().await,
        }
    };
    let result = tokio::select! {
        result = axum::serve(listener, app) => result.map_err(Into::into),
        _ = term.recv() => Ok(()),
        _ = interrupt.recv() => Ok(()),
        _ = stopped => Err(anyhow::anyhow!("Tailscale Serve ended. Check that HTTPS is enabled.")),
    };
    if let Some(proxy) = proxy {
        proxy.stop().await;
    }
    result
}

struct Proxy {
    child: tokio::process::Child,
    group: Pid,
}

impl Proxy {
    async fn stop(mut self) {
        let _ = kill_process_group(self.group, Signal::INT);
        let _ = tokio::time::timeout(Duration::from_secs(2), async {
            let _ = self.child.wait().await;
            while test_kill_process_group(self.group).is_ok() {
                tokio::time::sleep(Duration::from_millis(20)).await;
            }
        })
        .await;
    }
}

impl Drop for Proxy {
    fn drop(&mut self) {
        let _ = kill_process_group(self.group, Signal::KILL);
    }
}

async fn start_proxy() -> Result<Proxy> {
    address().await?;
    let status = AsyncCommand::new("tailscale")
        .args(["serve", "status", "--json"])
        .output()
        .await?;
    #[derive(serde::Deserialize)]
    struct Serve {
        #[serde(rename = "TCP")]
        tcp: Option<std::collections::HashMap<String, serde::de::IgnoredAny>>,
        #[serde(rename = "AllowFunnel")]
        funnel: Option<std::collections::HashMap<String, bool>>,
    }
    let config: Serve = serde_json::from_slice(&status.stdout)?;
    ensure!(
        status.status.success()
            && config.tcp.is_none_or(|ports| !ports.contains_key("443"))
            && config
                .funnel
                .is_none_or(|rules| !rules.values().any(|v| *v)),
        "Check existing Tailscale Serve or Funnel configuration before using port 443."
    );
    let child = AsyncCommand::new("tailscale")
        .args(["serve", "http://127.0.0.1:4188"])
        .process_group(0)
        .spawn()?;
    let group = child
        .id()
        .and_then(|id| Pid::from_raw(id as i32))
        .context("Missing Tailscale PID.")?;
    let mut proxy = Proxy { child, group };
    tokio::time::sleep(Duration::from_millis(450)).await;
    ensure!(
        proxy.child.try_wait()?.is_none(),
        "Could not start Tailscale Serve."
    );
    Ok(proxy)
}
