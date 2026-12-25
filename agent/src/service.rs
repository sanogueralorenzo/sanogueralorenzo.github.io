use crate::Access;
use anyhow::{Context, Result, bail, ensure};
use std::{
    env,
    fs::File,
    io::{Read, Write},
    os::unix::{fs::OpenOptionsExt, process::CommandExt},
    path::Path,
    process::{Command, Stdio},
    time::Duration,
};
use tokio::process::Command as AsyncCommand;

fn lock(access: &Access) -> Result<File> {
    Ok(File::options()
        .create(true)
        .truncate(false)
        .mode(0o600)
        .read(true)
        .write(true)
        .open(access.0.join("host.lock"))?)
}

pub fn claim(access: &Access) -> Result<File> {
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
            ensure!(
                pid > 1
                    && Command::new("kill")
                        .arg("-TERM")
                        .arg(pid.to_string())
                        .status()?
                        .success(),
                "Could not stop Agent."
            );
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
    let status: serde_json::Value = serde_json::from_slice(&output.stdout)?;
    ensure!(
        status["BackendState"] == "Running",
        "Connect to Tailscale first."
    );
    let dns = status["Self"]["DNSName"]
        .as_str()
        .context("Enable MagicDNS and HTTPS in Tailscale.")?
        .trim_end_matches('.');
    ensure!(
        !dns.is_empty()
            && status["CertDomains"]
                .as_array()
                .is_some_and(|domains| domains.iter().any(|v| v == dns)),
        "Enable MagicDNS and HTTPS on this tailnet first."
    );
    Ok(format!("https://{dns}"))
}

pub async fn tailscale() -> Result<tokio::process::Child> {
    address().await?;
    let status = AsyncCommand::new("tailscale")
        .args(["serve", "status", "--json"])
        .output()
        .await?;
    let config: serde_json::Value = serde_json::from_slice(&status.stdout)?;
    ensure!(
        status.status.success()
            && config["TCP"]["443"].is_null()
            && config["AllowFunnel"]
                .as_object()
                .is_none_or(|rules| !rules.values().any(|v| v == true)),
        "Check existing Tailscale Serve or Funnel configuration before using port 443."
    );
    let mut child = AsyncCommand::new("tailscale")
        .args(["serve", "http://127.0.0.1:4188"])
        .kill_on_drop(true)
        .spawn()?;
    tokio::time::sleep(Duration::from_millis(450)).await;
    ensure!(
        child.try_wait()?.is_none(),
        "Could not start Tailscale Serve."
    );
    Ok(child)
}
