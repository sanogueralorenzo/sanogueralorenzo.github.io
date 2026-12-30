use super::Message;
use crate::turn::{Session, Turn};
use anyhow::{Context, Result};
use serde::Deserialize;
use std::{
    collections::{HashMap, VecDeque},
    fs,
    io::{BufRead, BufReader},
    path::{Path, PathBuf},
};
use time::{OffsetDateTime, format_description::well_known::Rfc3339};
use uuid::Uuid;

pub async fn sessions(provider: &str, home: &Path) -> Result<Vec<Session>> {
    Ok(transcripts(provider, home, false)
        .await?
        .into_iter()
        .map(|(session, _)| session)
        .collect())
}

fn is_archived(path: &Path) -> bool {
    #[derive(Deserialize)]
    struct Marker {
        archived: bool,
    }
    let marker = path.with_extension("").join("archived.json");
    fs::read(marker)
        .ok()
        .and_then(|data| serde_json::from_slice::<Marker>(&data).ok())
        .is_some_and(|m| m.archived)
}

pub(super) async fn transcripts(
    provider: &str,
    home: &Path,
    archived: bool,
) -> Result<Vec<(Session, PathBuf)>> {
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
                if is_archived(&file.path()) != archived {
                    continue;
                }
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

pub async fn updated(home: &Path, id: &str) -> Result<u64> {
    let home = home.to_owned();
    let id = id.to_owned();
    tokio::task::spawn_blocking(move || {
        let time = transcript(&home, &id)?.metadata()?.modified()?;
        Ok(time.duration_since(std::time::UNIX_EPOCH)?.as_millis() as u64)
    })
    .await?
}

pub(super) fn transcript(home: &Path, id: &str) -> Result<PathBuf> {
    let file = format!("{}.jsonl", Uuid::parse_str(id)?);
    fs::read_dir(home.join("projects"))?
        .flatten()
        .map(|p| p.path().join(&file))
        .find(|p| p.is_file() && !is_archived(p))
        .context("Missing Claude transcript.")
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
pub(super) struct Entry {
    #[serde(rename = "type")]
    pub(super) kind: String,
    pub(super) tag: Option<String>,
    uuid: Option<String>,
    custom_title: Option<String>,
    ai_title: Option<String>,
    is_sidechain: Option<bool>,
    is_meta: Option<bool>,
    message: Option<Message>,
    cwd: Option<String>,
    timestamp: Option<String>,
    per_turn_effort: Option<String>,
    effort: Option<String>,
}

pub(super) fn message(entry: &Entry, title: &mut String, cwd: &mut String) -> Option<String> {
    if let Some(name) = entry.custom_title.as_ref().or(entry.ai_title.as_ref()) {
        *title = crate::turn::title(name);
    }
    if entry.is_sidechain == Some(true) || entry.is_meta == Some(true) {
        return None;
    }
    let text = entry.message.as_ref()?.text();
    if text.is_empty() {
        return None;
    }
    if entry.kind == "user" {
        if title.is_empty() {
            *title = crate::turn::title(&text);
        }
        if let Some(folder) = entry.cwd.as_deref() {
            *cwd = folder.to_owned();
        }
    }
    Some(text)
}

fn timestamp(entry: &Entry) -> Option<u64> {
    let time = OffsetDateTime::parse(entry.timestamp.as_deref()?, &Rfc3339).ok()?;
    u64::try_from(time.unix_timestamp_nanos() / 1_000_000).ok()
}

async fn read(
    home: &Path,
    id: &str,
    before: Option<&str>,
    limit: usize,
    targets: &[&str],
) -> Result<(Vec<Turn>, Option<String>, Session)> {
    let home = home.to_owned();
    let id = id.to_owned();
    let before = before.map(String::from);
    let targets: Vec<String> = targets.iter().map(|s| s.to_string()).collect();
    tokio::task::spawn_blocking(move || {
        let path = transcript(&home, &id)?;
        let mut turns = VecDeque::new();
        let mut session = Session::default();
        let mut current = Turn::default();
        let mut reader = BufReader::new(fs::File::open(path)?);
        let mut line = String::new();
        let mut found = HashMap::new();
        loop {
            line.clear();
            if reader.read_line(&mut line)? == 0 {
                break;
            }
            let Ok(entry) = serde_json::from_str::<Entry>(&line) else {
                continue;
            };
            let text = message(&entry, &mut session.title, &mut session.cwd);
            if entry.kind == "user" {
                let Some(text) = text else {
                    continue;
                };
                if !current.id.is_empty() {
                    turns.push_front(current);
                    turns.truncate(limit + 1);
                }
                current = Turn {
                    question: text,
                    created: timestamp(&entry).context("Missing timestamp.")?,
                    ..Default::default()
                };
            } else if entry.kind == "assistant"
                && entry.is_sidechain != Some(true)
                && entry.is_meta != Some(true)
                && !current.question.is_empty()
                && let Some(uuid) = entry.uuid.as_deref()
                && let Some(message) = entry.message.as_ref()
            {
                let effort = entry.per_turn_effort.as_deref().or(entry.effort.as_deref());
                if let Some(settings) = super::settings(message, effort) {
                    session.settings = settings;
                }
                let has_text = text.is_some();
                let mut pending = text.unwrap_or_else(|| std::mem::take(&mut current.answer));
                let updates = message.progress(&mut pending);
                if !updates.is_empty() {
                    current.progress.extend(updates);
                    current.id.clear();
                    current.answer.clear();
                    continue;
                }
                if !has_text {
                    current.answer = pending;
                    continue;
                }
                let text = pending;
                if before.as_deref() == Some(uuid) {
                    current = Turn::default();
                    break;
                }
                if targets.is_empty() {
                    current.duration_ms =
                        timestamp(&entry).and_then(|end| end.checked_sub(current.created));
                    current.id = uuid.into();
                    current.answer = text;
                } else if let Some(target) = targets.iter().find(|id| *id == uuid) {
                    found.entry(target).or_insert_with(|| Turn {
                        id: uuid.into(),
                        question: current.question.clone(),
                        created: current.created,
                        progress: current.progress.clone(),
                        answer: text,
                        ..Default::default()
                    });
                    if found.len() == targets.len() {
                        break;
                    }
                } else {
                    current.answer = text;
                }
            }
        }
        if !targets.is_empty() {
            let matches = targets
                .iter()
                .map(|id| found.remove(id).context("Missing Claude exchange."))
                .collect::<Result<_>>()?;
            return Ok((matches, None, session));
        }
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
    read(home, id, before, limit, &[]).await
}

pub async fn exchanges(home: &Path, id: &str, targets: &[&str]) -> Result<Vec<Turn>> {
    Ok(read(home, id, None, 0, targets).await?.0)
}
