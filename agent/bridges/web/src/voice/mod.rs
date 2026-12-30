mod dictation;
mod web;

use agent_engine::Realtime;
use anyhow::{Context, Result, ensure};
pub use dictation::transcribe;
use serde_json::json;
use std::{
    env,
    path::{Path, PathBuf},
    process::Stdio,
    time::Duration,
};
use tokio::{
    io::{AsyncBufReadExt, AsyncWriteExt, BufReader},
    process::Command,
};
pub use web::web;

async fn connecting<T>(setup: impl Future<Output = Result<T>>) -> Result<T> {
    tokio::time::timeout(Duration::from_secs(30), setup)
        .await
        .context("Voice connection timed out.")?
}

fn validate(offer: &str) -> Result<()> {
    ensure!(
        offer.starts_with("v=0") && offer.len() <= 65536 && offer.contains("m=audio "),
        "Invalid voice offer."
    );
    Ok(())
}

fn audio(dir: &Path) -> Command {
    #[cfg(target_os = "macos")]
    {
        Command::new(dir.join("audio/call"))
    }
    #[cfg(not(target_os = "macos"))]
    {
        let mut command = Command::new("node");
        command
            .current_dir(dir)
            .args(["--input-type=module", "-e", include_str!("linux.mjs")]);
        command
    }
}

pub async fn cli(home: PathBuf, target: Option<&str>) -> Result<()> {
    let dir = home.join(".local/lib/agent");
    let mut call = Realtime::local(&home)?;
    let cwd = env::current_dir()?;
    let thread = match target {
        Some(id) => Some(id.to_owned()),
        None => call.latest(&cwd).await?,
    };
    eprintln!(
        "Connecting to Codex · {} · Ctrl+C to end",
        thread.as_deref().unwrap_or("new chat")
    );
    let mut child = audio(&dir)
        .process_group(0)
        .stdin(Stdio::piped())
        .stdout(Stdio::piped())
        .kill_on_drop(true)
        .spawn()
        .context("Run agent/bridges/web/install.sh to install voice support.")?;
    let mut output = BufReader::new(child.stdout.take().unwrap()).lines();
    let mut input = child.stdin.take().unwrap();
    let listen = async {
        let mut events = connecting(async {
            let line = output.next_line().await?.context("Cannot start audio. Check microphone permission.")?;
            let offer: String = serde_json::from_str(&line)?;
            validate(&offer)?;
            let (_, answer, mut events) = call.connect(thread.as_deref(), &cwd, offer).await?;
            input.write_all(format!("{}\n", json!(answer)).as_bytes()).await?;
            tokio::select! {
                line = output.next_line() => ensure!(line?.as_deref() == Some("ready"), "Audio connection failed."),
                event = events.recv() => {
                    event.transpose()?;
                    anyhow::bail!("Voice ended before connecting.");
                }
            }
            Ok(events)
        }).await?;
        eprintln!("Listening · Speak to interrupt · Ctrl+C to end");
        tokio::select! {
            event = events.recv() => { event.transpose()?; }
            status = child.wait() => ensure!(status?.success(), "Audio disconnected."),
        }
        Ok(())
    };
    let result = tokio::select! {
        _ = tokio::signal::ctrl_c() => Ok(()),
        result = listen => result,
    };
    let stop = call.stop();
    drop(input);
    if tokio::time::timeout(Duration::from_millis(500), child.wait())
        .await
        .is_err()
    {
        let _ = child.kill().await;
    }
    if let Some(stop) = stop {
        let _ = stop.await;
    }
    result
}
