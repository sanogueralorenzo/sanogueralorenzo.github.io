use crate::{
    Host,
    turn::{Session, Turn},
};
use anyhow::{Context, Result, ensure};
use serde::Deserialize;
use serde_json::value::RawValue;
use std::{
    fs::{self, File},
    io::{BufRead, BufReader, Read, Seek, SeekFrom},
    path::{Path, PathBuf},
    process::Stdio,
    sync::Arc,
    time::{Duration, UNIX_EPOCH},
};
use tokio::{
    io::{AsyncBufReadExt, AsyncWriteExt},
    process::Command,
    sync::oneshot,
    time::timeout,
};
use uuid::Uuid;

fn logs(home: &Path) -> impl Iterator<Item = PathBuf> {
    fs::read_dir(home.join("projects"))
        .into_iter()
        .flatten()
        .flatten()
        .filter(|d| d.file_type().is_ok_and(|f| f.is_dir()))
        .flat_map(|project| fs::read_dir(project.path()).into_iter().flatten().flatten())
        .filter(|entry| entry.file_type().is_ok_and(|f| f.is_file()))
        .map(|e| e.path())
        .filter(|p| p.extension().is_some_and(|e| e == "jsonl"))
}

#[derive(Deserialize, Default)]
struct Archive {
    archived: bool,
    at: Option<String>,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct Entry<'a> {
    #[serde(rename = "type")]
    kind: Option<String>,
    uuid: Option<String>,
    cwd: Option<String>,
    custom_title: Option<String>,
    ai_title: Option<String>,
    summary: Option<String>,
    tag: Option<String>,
    timestamp: Option<String>,
    is_meta: Option<bool>,
    is_sidechain: Option<bool>,
    #[serde(borrow)]
    message: Option<&'a RawValue>,
}

#[derive(Deserialize)]
struct Message {
    content: Content,
}

#[derive(Deserialize)]
#[serde(untagged)]
enum Content {
    Text(String),
    Blocks(Vec<Block>),
}

#[derive(Deserialize)]
struct Block {
    #[serde(rename = "type")]
    kind: String,
    text: Option<String>,
}

fn text(message: Option<&RawValue>) -> String {
    let Some(message) = message.and_then(|v| serde_json::from_str::<Message>(v.get()).ok()) else {
        return String::new();
    };
    match message.content {
        Content::Text(text) => text,
        Content::Blocks(parts) => parts
            .iter()
            .filter(|p| p.kind == "text")
            .filter_map(|p| p.text.as_deref())
            .collect::<Vec<_>>()
            .join("\n"),
    }
}

fn summary(path: PathBuf, name: &str) -> Option<Session> {
    let id = path.file_stem()?.to_str()?;
    Uuid::parse_str(id).ok()?;
    let mut file = File::open(&path).ok()?;
    let meta = file.metadata().ok()?;
    let updated = meta
        .modified()
        .ok()?
        .duration_since(UNIX_EPOCH)
        .ok()?
        .as_millis() as u64;
    let mut data = vec![];
    const EDGE: u64 = 65536;
    file.by_ref().take(EDGE).read_to_end(&mut data).ok()?;
    if meta.len() > EDGE {
        if meta.len() > 2 * EDGE {
            data.push(b'\n');
            file.seek(SeekFrom::End(-(EDGE as i64))).ok()?;
        }
        file.read_to_end(&mut data).ok()?;
    }
    let archive: Archive = fs::read(path.with_extension("").join("archived.json"))
        .ok()
        .and_then(|b| serde_json::from_slice(&b).ok())
        .unwrap_or_default();
    let mut archived = archive.archived;
    let mut session = Session {
        key: format!("{name}:{id}"),
        updated,
        ..Default::default()
    };
    let mut titles = [String::new(), String::new(), String::new(), String::new()];
    for v in data
        .split(|&c| c == b'\n')
        .filter_map(|line| serde_json::from_slice::<Entry>(line).ok())
    {
        if v.is_sidechain == Some(true) {
            return None;
        }
        if session.cwd.is_empty()
            && let Some(c) = v.cwd
        {
            session.cwd = c;
        }
        for (i, field) in [v.custom_title, v.ai_title, v.summary]
            .into_iter()
            .enumerate()
        {
            if let Some(t) = field {
                titles[i] = t;
            }
        }
        if let Some(tag) = v.tag {
            session.pinned = tag.eq_ignore_ascii_case("pinned");
        }
        if v.kind.as_deref() == Some("user") && v.is_meta != Some(true) {
            let prompt = text(v.message);
            if prompt.is_empty() {
                continue;
            }
            if titles[3].is_empty() {
                titles[3] = prompt.chars().take(200).collect();
            }
            if v.timestamp > archive.at {
                archived = false;
            }
        }
    }
    if archived || session.cwd.is_empty() {
        return None;
    }
    session.title = titles
        .into_iter()
        .find(|s| !s.is_empty())
        .unwrap_or_else(|| "Untitled session".into());
    Some(session)
}

pub async fn list(home: &Path, name: &str) -> Result<Vec<Session>> {
    let (home, name) = (home.to_owned(), name.to_owned());
    Ok(tokio::task::spawn_blocking(move || {
        logs(&home)
            .filter_map(|path| summary(path, &name))
            .collect()
    })
    .await?)
}

pub async fn read(home: &Path, id: &str) -> Result<Option<Turn>> {
    let (home, id) = (home.to_owned(), id.to_owned());
    tokio::task::spawn_blocking(move || {
        let path = logs(&home)
            .find(|p| p.file_stem().is_some_and(|s| s == id.as_str()))
            .context("Claude session not found.")?;
        let mut turn = None;
        for line in BufReader::new(File::open(path)?).lines() {
            let line = line?;
            let Ok(v) = serde_json::from_str::<Entry>(&line) else {
                continue;
            };
            if v.is_meta == Some(true) || v.is_sidechain == Some(true) {
                continue;
            }
            let content = text(v.message);
            if content.is_empty() {
                continue;
            }
            if v.kind.as_deref() == Some("user") {
                turn = Some(Turn {
                    id: v.uuid.unwrap_or_else(|| id.clone()),
                    question: content,
                    ..Default::default()
                });
            } else if v.kind.as_deref() == Some("assistant")
                && let Some(run) = &mut turn
            {
                run.answer = content;
            }
        }
        Ok(turn)
    })
    .await?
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
