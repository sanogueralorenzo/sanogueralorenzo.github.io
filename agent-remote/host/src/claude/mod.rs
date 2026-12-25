mod history;
use crate::Host;
use anyhow::{Context, Result, ensure};
pub use history::{list, read};
use serde::Deserialize;
use std::{path::Path, process::Stdio, sync::Arc, time::Duration};
use tokio::{
    io::{AsyncBufReadExt, AsyncWriteExt},
    process::Command,
    sync::oneshot,
    time::timeout,
};
#[derive(Deserialize)]
struct Block {
    #[serde(rename = "type")]
    kind: String,
    text: Option<String>,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct Agent {
    session_id: Option<String>,
    id: Option<String>,
}

#[derive(Deserialize)]
#[serde(tag = "type", rename_all = "snake_case")]
enum Output {
    StreamEvent {
        event: Event,
    },
    Result {
        is_error: Option<bool>,
        result: Option<String>,
    },
    #[serde(other)]
    Other,
}

#[derive(Deserialize)]
#[serde(tag = "type", rename_all = "snake_case")]
enum Event {
    MessageStart,
    ContentBlockDelta {
        delta: Block,
    },
    #[serde(other)]
    Other,
}

pub async fn send(
    host: Arc<Host>,
    key: &str,
    home: &Path,
    fresh: bool,
    prompt: String,
) -> Result<()> {
    let id = key.split_once(':').context("Missing session.")?.1;
    if !fresh {
        let out = timeout(
            Duration::from_secs(8),
            Command::new("claude")
                .args(["agents", "--json"])
                .env("CLAUDE_CONFIG_DIR", home)
                .kill_on_drop(true)
                .output(),
        )
        .await??;
        ensure!(out.status.success(), "Could not check Claude sessions.");
        let active: Vec<Agent> = serde_json::from_slice(&out.stdout)?;
        ensure!(
            !active
                .iter()
                .any(|v| v.session_id.as_deref() == Some(id) || v.id.as_deref() == Some(id)),
            "This session is in use. Close it in Claude before resuming."
        );
    }
    let cwd = host.store.lock().threads[key].session.cwd.clone();
    let mut child = Command::new("claude")
        .args([
            "-p",
            if fresh { "--session-id" } else { "--resume" },
            id,
            "--output-format",
            "stream-json",
            "--verbose",
            "--include-partial-messages",
        ])
        .env("CLAUDE_CONFIG_DIR", home)
        .current_dir(cwd)
        .stdin(Stdio::piped())
        .stdout(Stdio::piped())
        .stderr(Stdio::null())
        .kill_on_drop(true)
        .spawn()
        .context("Could not start Claude. Check the CLI and working directory.")?;
    let mut stdin = child.stdin.take().unwrap();
    let mut lines = tokio::io::BufReader::new(child.stdout.take().unwrap()).lines();
    let (stop, mut cancel) = oneshot::channel();
    {
        let mut store = host.store.lock();
        let run = store
            .threads
            .get_mut(key)
            .and_then(|t| t.turn.as_mut())
            .context("Session no longer available.")?;
        run.interrupt = Some(stop);
        store.changed(key, false);
    }
    let key = key.to_owned();
    tokio::spawn(async move {
        let _ = stdin.write_all(prompt.as_bytes()).await;
        drop(stdin);
        let mut part = 0;
        let (mut stopped, mut error) = (
            false,
            "Claude disconnected. Check the host login.".to_owned(),
        );
        loop {
            let line = tokio::select! {
                _ = &mut cancel => {
                    stopped = true;
                    error.clear();
                    if let Some(pid) = child.id() {
                        let _ = Command::new("kill").args(["-INT",&pid.to_string()]).status().await;
                    }
                    if timeout(Duration::from_secs(4), child.wait()).await.is_err() {
                        let _ = child.kill().await;
                    }
                    break
                }
                line = lines.next_line() => line,
            };
            let Ok(Some(line)) = line else { break };
            let Ok(v) = serde_json::from_str::<Output>(&line) else {
                continue;
            };
            let mut store = host.store.lock();
            let Some(run) = store.threads.get_mut(&key).and_then(|t| t.turn.as_mut()) else {
                break;
            };
            match v {
                Output::StreamEvent {
                    event: Event::MessageStart,
                } => part += 1,
                Output::StreamEvent {
                    event: Event::ContentBlockDelta { delta },
                } if delta.kind == "text_delta" => {
                    run.write(
                        &part.to_string(),
                        delta.text.as_deref().unwrap_or_default(),
                        false,
                    );
                    store.changed(&key, false);
                }
                Output::Result { is_error, result } => {
                    if is_error == Some(true) {
                        error = result.unwrap_or_else(|| "Claude could not finish.".into());
                    } else {
                        error.clear();
                        if let Some(text) = result.filter(|s| !s.is_empty()) {
                            run.write("", &text, true);
                        }
                    }
                    break;
                }
                _ => {}
            }
        }
        {
            let mut store = host.store.lock();
            if let Some(t) = store.threads.get_mut(&key) {
                t.finish(&error, stopped);
            }
            store.changed(&key, true);
        }
        let _ = timeout(Duration::from_secs(5), child.wait()).await;
    });
    Ok(())
}
