use crate::{Host, access::Device, config::Config};
use anyhow::{Context, Result, bail, ensure};
use axum::{
    body::Body,
    http::header,
    response::{IntoResponse, Response},
};
use serde_json::json;
use std::{
    env,
    path::{Path, PathBuf},
    process::Stdio,
    sync::Arc,
    time::Duration,
};
use tokio::{
    io::{AsyncBufReadExt, AsyncWriteExt, BufReader},
    process::Command,
};

pub async fn web(
    host: Arc<Host>,
    mut device: Device,
    key: String,
    offer: String,
) -> Result<Response> {
    let (provider, thread) = if key.is_empty() {
        ("codex", None)
    } else {
        let (provider, id) = key.split_once(':').context("Select a Codex chat.")?;
        let store = host.store.lock();
        let chat = store.threads.get(&key).context("Select the chat again.")?;
        ensure!(
            !chat.session.busy,
            "Wait for the current turn to finish before calling."
        );
        (provider, Some(id))
    };
    let api = host
        .codex
        .get(provider)
        .context("Live voice requires a Codex chat.")?;
    let mut call = api.call(&host, thread, &host.config.folder, offer).await?;
    let body = async_stream::stream! {
        let mut heartbeat = tokio::time::interval(Duration::from_secs(5));
        loop {
            let line = tokio::select! {
                event = call.events.recv() => match event {
                    Some(Ok(sdp)) => json!({"sdp":sdp}).to_string(),
                    Some(Err(error)) => json!({"error":error.to_string()}).to_string(),
                    None => break,
                },
                _ = heartbeat.tick() => String::new()
            };
            if !device.allowed() { break }
            yield Ok::<_,std::convert::Infallible>(line + "\n");
        }
    };
    Ok((
        [(header::CONTENT_TYPE, "application/x-ndjson")],
        Body::from_stream(body),
    )
        .into_response())
}

fn audio(dir: &Path) -> Command {
    if cfg!(target_os = "macos") {
        Command::new(dir.join("call"))
    } else {
        let mut command = Command::new("node");
        command.arg(dir.join("call.mjs"));
        command
    }
}

pub async fn cli(home: PathBuf, target: Option<&str>) -> Result<()> {
    let dir = home.join(".local/lib/agent/audio");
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
            api.call(&host,thread.as_deref(),&cwd,offer).await
        } => result?,
    };
    let result = tokio::select! {
        _ = &mut interrupt => Ok(()),
        result = async {
            let mut answered = false;
            let mut ready = false;
            let deadline = tokio::time::sleep(Duration::from_secs(35));
            tokio::pin!(deadline);
            loop {
                tokio::select! {
                    _ = &mut deadline, if !ready => bail!("Voice connection timed out."),
                    event = call.events.recv() => {
                        let Some(answer) = event else {
                            ensure!(ready, "Voice ended before connecting.");
                            break;
                        };
                        input.write_all(format!("{}\n",json!(answer?)).as_bytes()).await?;
                        answered = true;
                    },
                    line = output.next_line(), if !ready && answered => {
                        ensure!(line?.as_deref() == Some("ready"),"Audio connection failed.");
                        eprintln!("Listening · Speak to interrupt · Ctrl+C to end");
                        ready = true;
                    },
                    status = child.wait() => {
                        ensure!(status?.success() && ready, "Audio disconnected.");
                        break;
                    },
                }
            }
            Ok(())
        } => result,
    };
    drop(input);
    if tokio::time::timeout(Duration::from_millis(500), child.wait())
        .await
        .is_err()
    {
        let _ = child.kill().await;
    }
    drop(call.events);
    let _ = call.task.await;
    result
}
