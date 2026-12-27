use crate::turn::{Session, Turn};
use anyhow::{Context, Result};
use serde_json::Value;
use std::{
    collections::VecDeque,
    fs,
    io::{BufRead, BufReader},
    path::{Path, PathBuf},
};
use time::{OffsetDateTime, format_description::well_known::Rfc3339};
use uuid::Uuid;

pub async fn sessions(provider: &str, home: &Path) -> Result<Vec<Session>> {
    Ok(transcripts(provider, home)
        .await?
        .into_iter()
        .map(|(session, _)| session)
        .collect())
}

pub(super) async fn transcripts(provider: &str, home: &Path) -> Result<Vec<(Session, PathBuf)>> {
    let projects = home.join("projects");
    let provider = provider.to_owned();
    tokio::task::spawn_blocking(move || {
        let mut sessions = vec![];
        if !projects.try_exists()? {
            return Ok(sessions);
        }
        for project in fs::read_dir(projects)?.flatten() {
            let Ok(files) = fs::read_dir(project.path()) else {
                continue;
            };
            for file in files.flatten() {
                let name = file.file_name();
                let Some(id) = name
                    .to_str()
                    .and_then(|name| name.strip_suffix(".jsonl"))
                    .and_then(|id| Uuid::parse_str(id).ok())
                else {
                    continue;
                };
                let Ok(modified) = file.metadata().and_then(|m| m.modified()) else {
                    continue;
                };
                let updated = modified.duration_since(std::time::UNIX_EPOCH)?.as_millis() as u64;
                sessions.push((
                    Session {
                        key: format!("{provider}:{id}"),
                        updated,
                        ..Default::default()
                    },
                    file.path(),
                ));
            }
        }
        Ok(sessions)
    })
    .await?
}

pub(super) fn transcript(home: &Path, id: &str) -> Result<PathBuf> {
    let file = format!("{}.jsonl", Uuid::parse_str(id)?);
    fs::read_dir(home.join("projects"))?
        .flatten()
        .map(|p| p.path().join(&file))
        .find(|p| p.is_file())
        .context("Missing Claude transcript.")
}

pub(super) fn message(entry: &Value, title: &mut String, cwd: &mut String) -> Option<String> {
    if let Some(name) = entry["customTitle"]
        .as_str()
        .or_else(|| entry["aiTitle"].as_str())
    {
        *title = crate::turn::title(name);
    }
    if entry["isSidechain"] == true || entry["isMeta"] == true {
        return None;
    }
    let content = &entry["message"]["content"];
    let text = match content {
        Value::String(text) => text.clone(),
        Value::Array(parts) => parts
            .iter()
            .filter(|p| p["type"] == "text")
            .filter_map(|p| p["text"].as_str())
            .collect::<Vec<_>>()
            .join("\n"),
        _ => return None,
    };
    if text.is_empty() {
        return None;
    }
    if entry["type"] == "user" {
        if title.is_empty() {
            *title = crate::turn::title(&text);
        }
        if let Some(folder) = entry["cwd"].as_str() {
            *cwd = folder.to_owned();
        }
    }
    Some(text)
}

async fn read(
    home: &Path,
    id: &str,
    before: Option<&str>,
    limit: usize,
    target: Option<&str>,
) -> Result<(Vec<Turn>, Option<String>, Session)> {
    let home = home.to_owned();
    let id = id.to_owned();
    let before = before.map(String::from);
    let target = target.map(String::from);
    tokio::task::spawn_blocking(move || {
        let path = transcript(&home, &id)?;
        let mut turns = VecDeque::new();
        let mut session = Session::default();
        let mut current = Turn::default();
        for line in BufReader::new(fs::File::open(path)?).lines() {
            let Ok(entry) = serde_json::from_str::<Value>(&line?) else {
                continue;
            };
            let Some(text) = message(&entry, &mut session.title, &mut session.cwd) else {
                continue;
            };
            if entry["type"] == "user" {
                if !current.id.is_empty() {
                    turns.push_front(current);
                    turns.truncate(limit + 1);
                }
                let created = OffsetDateTime::parse(
                    entry["timestamp"].as_str().context("Missing timestamp.")?,
                    &Rfc3339,
                )?
                .unix_timestamp_nanos()
                    / 1_000_000;
                current = Turn {
                    question: text,
                    created: created as u64,
                    ..Default::default()
                };
            } else if entry["type"] == "assistant"
                && !current.question.is_empty()
                && let Some(uuid) = entry["uuid"].as_str()
            {
                let effort = entry["perTurnEffort"]
                    .as_str()
                    .or_else(|| entry["effort"].as_str());
                if let Some(settings) = super::settings(&entry["message"], effort) {
                    session.settings = settings;
                }
                if entry["message"]["stop_reason"] == "tool_use" {
                    current.progress.push(text);
                    continue;
                }
                if before.as_deref() == Some(uuid) {
                    current = Turn::default();
                    break;
                }
                current.id = uuid.into();
                current.answer = text;
                if target.as_deref() == Some(uuid) {
                    return Ok((vec![current], None, session));
                }
            }
        }
        anyhow::ensure!(target.is_none(), "Missing Claude exchange.");
        if !current.id.is_empty() {
            turns.push_front(current);
        }
        let more = turns.len() > limit;
        turns.truncate(limit);
        let cursor = more.then(|| turns.back().unwrap().id.clone());
        Ok((turns.into(), cursor, session))
    })
    .await?
}

pub async fn turns(
    home: &Path,
    id: &str,
    before: Option<&str>,
    limit: usize,
) -> Result<(Vec<Turn>, Option<String>, Session)> {
    read(home, id, before, limit, None).await
}

pub async fn exchange(home: &Path, id: &str, uuid: &str) -> Result<Turn> {
    read(home, id, None, 1, Some(uuid))
        .await?
        .0
        .pop()
        .context("Missing Claude exchange.")
}
