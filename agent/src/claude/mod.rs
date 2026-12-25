mod history;
use crate::Host;
use anyhow::{Context, Result, ensure};
pub use history::{exchange, sessions, turns};

use serde::Deserialize;
use std::{path::Path, process::Stdio, sync::Arc, time::Duration};
use tokio::{
    io::{AsyncBufReadExt, AsyncWriteExt},
    process::Command,
    sync::oneshot,
    time::timeout,
};
#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct Agent {
    session_id: Option<String>,
    id: Option<String>,
}

#[derive(Deserialize)]
#[serde(tag = "type", rename_all = "snake_case")]
enum Output {
    Assistant {
        uuid: String,
        message: serde_json::Value,
    },
    Result {
        is_error: Option<bool>,
        result: Option<String>,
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
    let id = key.split_once(':').context("Missing request.")?.1;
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
        ensure!(out.status.success(), "Could not check Claude.");
        let active: Vec<Agent> = serde_json::from_slice(&out.stdout)?;
        ensure!(
            !active
                .iter()
                .any(|v| v.session_id.as_deref() == Some(id) || v.id.as_deref() == Some(id)),
            "Claude is already working on this request."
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
            .context("Request no longer available.")?;
        run.interrupt = Some(stop);
        store.changed(key, false);
    }
    let key = key.to_owned();
    tokio::spawn(async move {
        let _ = stdin.write_all(prompt.as_bytes()).await;
        drop(stdin);
        let mut uuid = String::new();
        let mut answer = String::new();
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
            if let Output::Assistant {
                uuid: value,
                message,
            } = v
            {
                uuid = value;
                if let Some(name) = message["content"]
                    .as_array()
                    .and_then(|items| items.iter().find(|v| v["type"] == "tool_use"))
                    .and_then(|v| v["name"].as_str())
                {
                    let progress = match name {
                        "Read" | "Glob" | "Grep" => "Reading files",
                        "Write" | "Edit" | "MultiEdit" => "Editing files",
                        "Bash" => "Running a command",
                        "WebSearch" | "WebFetch" => "Searching the web",
                        _ => "Using a tool",
                    };
                    let mut store = host.store.lock();
                    if let Some(turn) = store.threads.get_mut(&key).and_then(|t| t.turn.as_mut())
                        && turn.progress != progress
                    {
                        turn.progress = progress.into();
                        store.changed(&key, false);
                    }
                }
            } else if let Output::Result { is_error, result } = v {
                if is_error == Some(true) {
                    error = result.unwrap_or_else(|| "Claude could not finish.".into());
                } else {
                    error.clear();
                    answer = result.unwrap_or_default();
                }
                break;
            }
        }
        {
            let mut store = host.store.lock();
            if let Some(t) = store.threads.get_mut(&key) {
                if let Some(run) = &mut t.turn {
                    if !uuid.is_empty() {
                        run.id = uuid;
                    }
                    run.answer = answer;
                }
                t.finish(&error, stopped);
            }
            store.changed(&key, true);
        }
        let _ = timeout(Duration::from_secs(5), child.wait()).await;
    });
    Ok(())
}
