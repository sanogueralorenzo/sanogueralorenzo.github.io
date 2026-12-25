use crate::turn::Turn;
use anyhow::{Context, Result, bail};
use serde_json::Value;
use std::{
    fs,
    io::{BufRead, BufReader},
    path::Path,
};
use uuid::Uuid;

pub async fn exchange(home: &Path, id: &str, uuid: &str) -> Result<Turn> {
    let projects = home.join("projects");
    let file = format!("{}.jsonl", Uuid::parse_str(id)?);
    let uuid = uuid.to_owned();
    tokio::task::spawn_blocking(move || {
        let path = fs::read_dir(projects)?
            .flatten()
            .map(|p| p.path().join(&file))
            .find(|p| p.is_file())
            .context("Missing Claude transcript.")?;
        let mut turn = Turn::default();
        for line in BufReader::new(fs::File::open(path)?).lines() {
            let Ok(entry) = serde_json::from_str::<Value>(&line?) else {
                continue;
            };
            if entry["isSidechain"] == true || entry["isMeta"] == true {
                continue;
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
                _ => continue,
            };
            if entry["type"] == "user" && !text.is_empty() {
                turn.question = text;
            } else if entry["type"] == "assistant"
                && entry["uuid"] == uuid
                && !turn.question.is_empty()
            {
                turn.answer = text;
                return Ok(turn);
            }
        }
        bail!("Missing Claude exchange.")
    })
    .await?
}
