use crate::tailscale;
use agent_sessions::{
    Access,
    server::{self, Host},
};
use anyhow::{Context, Result, bail};
use qrcode::{QrCode, render::unicode};
use rustix::process::{Pid, Signal, kill_process};
use std::{
    env,
    fs::File,
    io::{self, Read, Seek, SeekFrom, Write},
    os::unix::{fs::OpenOptionsExt, process::CommandExt},
    path::{Path, PathBuf},
    process::{Command, ExitCode, Stdio},
    time::Duration,
};
use tokio::signal::unix::{SignalKind, signal};

fn lock(access: &Access) -> Result<File> {
    Ok(File::options()
        .create(true)
        .truncate(false)
        .mode(0o600)
        .read(true)
        .write(true)
        .open(access.storage.dir.join("host.lock"))?)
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

pub fn manage(home: &Path, action: &str, tailscale: bool) -> Result<ExitCode> {
    let access = Access::new(home)?;
    let pid = running(&access)?;
    match (action, pid) {
        ("start", None) => {
            let path = access.storage.dir.join("host.log");
            let mut log = File::options()
                .create(true)
                .read(true)
                .append(true)
                .mode(0o600)
                .open(&path)?;
            let offset = log.metadata()?.len();
            let mut child = Command::new(env::current_exe()?)
                .arg("serve")
                .args(tailscale.then_some("--tailscale"))
                .process_group(0)
                .stdin(Stdio::null())
                .stdout(log.try_clone()?)
                .stderr(log.try_clone()?)
                .spawn()?;
            for _ in 0..100 {
                if child.try_wait()?.is_some() {
                    log.seek(SeekFrom::Start(offset))?;
                    if io::copy(&mut log, &mut io::stderr())? > 0 {
                        return Ok(ExitCode::FAILURE);
                    }
                    break;
                }
                if running(&access)? == Some(child.id()) {
                    if tailscale {
                        println!(
                            "Agent started locally. Run agent pair --tailscale when connected."
                        );
                    } else {
                        println!("Agent started. Run agent pair.");
                    }
                    return Ok(ExitCode::SUCCESS);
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
                    return Ok(ExitCode::SUCCESS);
                }
                std::thread::sleep(Duration::from_millis(50));
            }
            bail!("Agent is still stopping.")
        }
        ("start", Some(_)) if tailscale => {
            bail!("Stop Agent before changing network settings.")
        }
        (_, Some(pid)) => println!("Agent is running on http://127.0.0.1:4188 (PID {pid})."),
        (_, None) => println!("Agent is stopped."),
    }
    Ok(ExitCode::SUCCESS)
}

pub async fn serve(home: PathBuf, tailscale: bool) -> Result<()> {
    let host = Host::new(home, None)?;
    let app = server::router(host.clone(), None);
    let listener = tokio::net::TcpListener::bind("127.0.0.1:4188").await?;
    let mut term = signal(SignalKind::terminate())?;
    let mut interrupt = signal(SignalKind::interrupt())?;
    let _lock = claim(&host.access)?;
    println!("Agent listening at http://127.0.0.1:4188");
    let mut proxy = None;
    let result = tokio::select! {
        _ = host.engine.clone().run() => Ok(()),
        result = axum::serve(listener, app) => result.map_err(Into::into),
        _ = term.recv() => Ok(()),
        _ = interrupt.recv() => Ok(()),
        result = tailscale::maintain(&mut proxy), if tailscale => result,
    };
    if let Some(proxy) = proxy {
        proxy.stop().await;
    }
    result
}

pub async fn print_link(access: &Access, target: Option<&str>) -> Result<()> {
    match target {
        Some("revoke") => {
            access.revoke(None)?;
            println!("All devices disconnected.");
        }
        _ => {
            let origin = if target == Some("--tailscale") {
                crate::tailscale::address().await?
            } else {
                "http://127.0.0.1:4188".into()
            };
            let link = format!("{origin}/#{}", access.invite()?);
            println!(
                "{}",
                QrCode::new(&link)?.render::<unicode::Dense1x2>().build()
            );
            println!("Single use, expires in five minutes.\n{link}");
        }
    }
    Ok(())
}
