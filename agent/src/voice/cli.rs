use super::{Call, connecting};
use crate::{Access, codex::Codex, config::provider_home};
use anyhow::{Context, Result, ensure};
use serde_json::json;
use std::{
    env,
    path::{Path, PathBuf},
    process::Stdio,
    sync::{Arc, Weak},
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
    let api = Arc::new(Codex::new(
        "codex".into(),
        provider_home(&home, "codex", false),
        None,
        Weak::new(),
    ));
    let mut call = Call::new(&api, &Access::new(&home)?)?;
    let cwd = env::current_dir()?;
    let thread = match target {
        Some(id) => Some(id.to_owned()),
        None => api
            .sessions(None, 20, None, Some(&cwd), false)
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
    let listen = async {
        let mut events = connecting(async {
            let line = output.next_line().await?.context("Cannot start audio. Check microphone permission.")?;
            let offer = serde_json::from_str(&line)?;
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
