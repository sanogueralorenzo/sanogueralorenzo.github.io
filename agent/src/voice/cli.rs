use crate::{Host, config::Config};
use anyhow::{Context, Result, ensure};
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
    let host = Host::new(Config::load(home, false)?, None)?;
    let api = &host.codex["codex"];
    let cwd = env::current_dir()?;
    let thread = match target {
        Some(id) => Some(id.to_owned()),
        None => api
            .sessions(None, 20, None, Some(&cwd))
            .await?
            .0
            .first()
            .and_then(|s| s.key.split_once(':'))
            .map(|(_, id)| id.to_owned()),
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
        .context("Run agent/install.sh to install voice support.")?;
    let mut output = BufReader::new(child.stdout.take().unwrap()).lines();
    let mut input = child.stdin.take().unwrap();
    let interrupt = tokio::signal::ctrl_c();
    tokio::pin!(interrupt);
    let mut call = tokio::select! {
        _ = &mut interrupt => return Ok(()),
        result = async {
            let line = output.next_line().await?.context("Cannot start audio. Check microphone permission.")?;
            let offer = serde_json::from_str(&line)?;
            super::Call::start(api, &host, thread.as_deref(), &cwd, offer).await
        } => result?,
    };
    let result = tokio::select! {
        _ = &mut interrupt => Ok(()),
        result = async {
            let answer = call.answer().await?;
            input.write_all(format!("{}\n", json!(answer)).as_bytes()).await?;
            let connected = async {
                let line = tokio::time::timeout(Duration::from_secs(30), output.next_line())
                    .await.context("Audio connection timed out.")??;
                ensure!(line.as_deref() == Some("ready"), "Audio connection failed.");
                eprintln!("Listening · Speak to interrupt · Ctrl+C to end");
                ensure!(child.wait().await?.success(), "Audio disconnected.");
                Ok(())
            };
            tokio::select! {
                event = call.events.recv() => {
                    if let Some(event) = event { event?; }
                    Ok(())
                }
                result = connected => result,
            }
        } => result,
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
