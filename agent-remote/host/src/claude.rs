use crate::{
    Host,
    turn::{Session, Turn},
};
use anyhow::{Context, Result, ensure};
use serde_json::Value;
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

fn text(v: &Value) -> String {
    let content = &v["message"]["content"];
    if let Some(s) = content.as_str() {
        return s.into();
    }
    content
        .as_array()
        .into_iter()
        .flatten()
        .filter(|p| p["type"] == "text")
        .filter_map(|p| p["text"].as_str())
        .collect::<Vec<_>>()
        .join("\n")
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
    let archive: Value = fs::read(path.with_extension("").join("archived.json"))
        .ok()
        .and_then(|b| serde_json::from_slice(&b).ok())
        .unwrap_or_default();
    let mut archived = archive["archived"] == true;
    let mut session = Session {
        key: format!("{name}:{id}"),
        updated,
        ..Default::default()
    };
    let mut titles = [String::new(), String::new(), String::new(), String::new()];
    for v in data
        .split(|&c| c == b'\n')
        .filter_map(|line| serde_json::from_slice::<Value>(line).ok())
    {
        if v["isSidechain"] == true {
            return None;
        }
        if session.cwd.is_empty()
            && let Some(c) = v["cwd"].as_str()
        {
            session.cwd = c.into();
        }
        for (i, field) in ["customTitle", "aiTitle", "summary"].iter().enumerate() {
            if let Some(t) = v[*field].as_str() {
                titles[i] = t.into();
            }
        }
        if let Some(tag) = v["tag"].as_str() {
            session.pinned = tag.eq_ignore_ascii_case("pinned");
        }
        if v["type"] == "user" && v["isMeta"] != true {
            let prompt = text(&v);
            if prompt.is_empty() {
                continue;
            }
            if titles[3].is_empty() {
                titles[3] = prompt.chars().take(200).collect();
            }
            if v["timestamp"].as_str() > archive["at"].as_str() {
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
            let Ok(v) = serde_json::from_str::<Value>(&line?) else {
                continue;
            };
            if v["isMeta"] == true || v["isSidechain"] == true {
                continue;
            }
            let content = text(&v);
            if content.is_empty() {
                continue;
            }
            if v["type"] == "user" {
                turn = Some(Turn {
                    id: v["uuid"].as_str().unwrap_or(&id).into(),
                    question: content,
                    ..Default::default()
                });
            } else if v["type"] == "assistant"
                && let Some(run) = &mut turn
            {
                run.answer = content;
            }
        }
        Ok(turn)
    })
    .await?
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
        let active: Vec<Value> = serde_json::from_slice(&out.stdout)?;
        ensure!(
            !active.iter().any(|v| v["sessionId"] == id || v["id"] == id),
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
            let Ok(v) = serde_json::from_str::<Value>(&line) else {
                continue;
            };
            let mut store = host.store.lock();
            let Some(run) = store.threads.get_mut(&key).and_then(|t| t.turn.as_mut()) else {
                break;
            };
            let event = &v["event"];
            if event["type"] == "message_start" {
                part += 1;
            }
            if event["delta"]["type"] == "text_delta" {
                run.write(
                    &part.to_string(),
                    event["delta"]["text"].as_str().unwrap_or_default(),
                    false,
                );
                store.changed(&key, false);
            } else if v["type"] == "result" {
                if v["is_error"] == true {
                    error = v["result"]
                        .as_str()
                        .unwrap_or("Claude could not finish.")
                        .into();
                } else {
                    error.clear();
                    if let Some(text) = v["result"].as_str().filter(|s| !s.is_empty()) {
                        run.write("", text, true);
                    }
                }
                break;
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
