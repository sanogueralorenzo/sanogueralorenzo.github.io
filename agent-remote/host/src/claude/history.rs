use super::Block;
use crate::turn::{Session, Turn};
use anyhow::{Context, Result};
use serde::Deserialize;
use serde_json::value::RawValue;
use std::{
    fs::{self, File},
    io::{Read, Seek, SeekFrom},
    path::{Path, PathBuf},
    time::UNIX_EPOCH,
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

pub async fn list(home: &Path, name: &str, only: Option<&str>) -> Result<Vec<Session>> {
    let only = only.map(str::to_owned);
    let (home, name) = (home.to_owned(), name.to_owned());
    Ok(tokio::task::spawn_blocking(move || {
        logs(&home)
            .filter(|p| {
                only.as_ref()
                    .is_none_or(|id| p.file_stem().is_some_and(|s| s == id.as_str()))
            })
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
        latest(File::open(path)?, &id)
    })
    .await?
}

fn latest(mut file: File, id: &str) -> Result<Option<Turn>> {
    let mut end = file.metadata()?.len();
    let mut buffer = vec![0; 65536];
    let mut line = Vec::new();
    let mut answer = String::new();
    while end > 0 {
        let len = end.min(buffer.len() as u64) as usize;
        end -= len as u64;
        file.seek(SeekFrom::Start(end))?;
        file.read_exact(&mut buffer[..len])?;
        for &byte in buffer[..len]
            .iter()
            .rev()
            .chain((end == 0).then_some(&b'\n'))
        {
            if byte != b'\n' {
                line.push(byte);
                continue;
            }
            line.reverse();
            if let Ok(v) = serde_json::from_slice::<Entry>(&line)
                && v.is_meta != Some(true)
                && v.is_sidechain != Some(true)
            {
                match v.kind.as_deref() {
                    Some("user") => {
                        let question = text(v.message);
                        if !question.is_empty() {
                            return Ok(Some(Turn {
                                id: v.uuid.unwrap_or_else(|| id.into()),
                                question,
                                answer,
                                ..Default::default()
                            }));
                        }
                    }
                    Some("assistant") if answer.is_empty() => answer = text(v.message),
                    _ => {}
                }
            }
            line.clear();
        }
    }
    Ok(None)
}
