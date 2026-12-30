mod history;
mod pins;
use crate::{
    Host,
    turn::{
        ModelSettings,
        progress::{Tool, Update, commentary},
    },
};
use anyhow::{Context, Result, ensure};
pub use history::{exchanges, sessions, turns, updated};
pub use pins::{Catalog, directory, pin, pins};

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
        message: Message,
        effort: Option<String>,
        #[serde(rename = "perTurnEffort")]
        per_turn_effort: Option<String>,
    },
    Result {
        duration_ms: Option<u64>,
        is_error: Option<bool>,
        result: Option<String>,
    },
    #[serde(other)]
    Other,
}

#[derive(Deserialize)]
struct Message {
    model: Option<String>,
    stop_reason: Option<String>,
    content: Content,
}

#[derive(Deserialize)]
#[serde(untagged)]
enum Content {
    Text(String),
    Parts(Vec<Part>),
}

#[derive(Deserialize)]
#[serde(tag = "type", rename_all = "snake_case")]
enum Part {
    Text {
        text: String,
    },
    #[serde(alias = "server_tool_use", alias = "mcp_tool_use")]
    ToolUse {
        #[serde(default)]
        name: String,
        server_name: Option<String>,
        #[serde(default)]
        input: serde_json::Value,
    },
    #[serde(other)]
    Other,
}

impl Part {
    fn text(&self) -> Option<&str> {
        match self {
            Self::Text { text } => Some(text),
            _ => None,
        }
    }
}

impl Message {
    fn tools(&self) -> Vec<Update> {
        let Content::Parts(parts) = &self.content else {
            return vec![];
        };
        parts
            .iter()
            .filter_map(|part| match part {
                Part::ToolUse {
                    name,
                    server_name,
                    input,
                } => Some(Tool::named(
                    server_name.as_deref().unwrap_or_default(),
                    name,
                    input,
                )),
                _ => None,
            })
            .collect()
    }

    fn text(&self) -> String {
        match &self.content {
            Content::Text(text) => text.clone(),
            Content::Parts(parts) => parts
                .iter()
                .filter_map(Part::text)
                .collect::<Vec<_>>()
                .join("\n"),
        }
    }

    fn progress(&self, pending: &mut String) -> Vec<Update> {
        let tools = self.tools();
        if tools.is_empty() && self.stop_reason.as_deref() != Some("tool_use") {
            return Vec::new();
        }
        let mut updates = Vec::new();
        commentary(&mut updates, std::mem::take(pending));
        updates.extend(tools);
        updates
    }
}

fn settings(message: &Message, effort: Option<&str>) -> Option<ModelSettings> {
    let model = message.model.as_deref().filter(|m| *m != "<synthetic>")?;
    Some(ModelSettings {
        model: Some(model.into()),
        effort: effort.map(String::from),
    })
}

pub async fn update(home: &Path, id: &str, action: &str) -> Result<()> {
    let lib = std::env::home_dir()
        .context("Missing home directory.")?
        .join(".local/lib/agent");
    let mut command = Command::new("node");
    command
        .current_dir(lib)
        .env("CLAUDE_CONFIG_DIR", home)
        .args([
            "--input-type=module",
            "-e",
            include_str!("session.mjs"),
            id,
            action,
        ])
        .kill_on_drop(true);
    let result = timeout(Duration::from_secs(10), command.output())
        .await
        .context("Claude session update timed out.")?
        .context("Cannot run the Claude SDK. Run install.sh and check Node.js.")?;
    ensure!(
        result.status.success(),
        "Could not update the Claude session."
    );
    Ok(())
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
        store.changed(key);
    }
    let key = key.to_owned();
    tokio::spawn(async move {
        let _ = stdin.write_all(prompt.as_bytes()).await;
        drop(stdin);
        let mut uuid = String::new();
        let mut answer = String::new();
        let mut pending = String::new();
        let mut duration_ms = None;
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
                effort,
                per_turn_effort,
            } = v
            {
                uuid = value;
                if let Some(settings) = settings(&message, per_turn_effort.or(effort).as_deref()) {
                    host.store.lock().set_model(&key, &settings);
                }
                let text = message.text();
                if !text.is_empty() {
                    pending = text;
                }
                let updates = message.progress(&mut pending);
                if !updates.is_empty() {
                    let mut store = host.store.lock();
                    if let Some(turn) = store.threads.get_mut(&key).and_then(|t| t.turn.as_mut()) {
                        turn.progress.extend(updates);
                        store.progress_changed(&key);
                    }
                }
            } else if let Output::Result {
                is_error,
                result,
                duration_ms: duration,
            } = v
            {
                duration_ms = duration;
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
                    run.duration_ms = duration_ms;
                }
                t.finish(&error, stopped);
            }
            store.changed(&key);
        }
        let _ = timeout(Duration::from_secs(5), child.wait()).await;
    });
    Ok(())
}
