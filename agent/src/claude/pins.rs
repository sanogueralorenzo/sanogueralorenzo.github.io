use super::history::{transcript, transcripts, turns};
use crate::turn::Session;
use anyhow::{Context, Result, ensure};
use std::{
    collections::HashMap,
    fs::File,
    io::{BufRead, BufReader},
    path::{Path, PathBuf},
    time::Duration,
};
use tokio::{process::Command, time::timeout};

async fn tag(path: PathBuf) -> Result<String> {
    tokio::task::spawn_blocking(move || {
        let mut reader = BufReader::new(File::open(path)?);
        let mut tag = String::new();
        let mut line = String::new();
        while reader.read_line(&mut line)? != 0 {
            if line.contains("\"tag\"")
                && let Ok(entry) = serde_json::from_str::<serde_json::Value>(&line)
                && entry["type"] == "tag"
                && let Some(value) = entry["tag"].as_str()
            {
                tag = value.to_owned();
            }
            line.clear();
        }
        Ok(tag)
    })
    .await?
}

pub async fn pins(
    provider: &str,
    home: &Path,
    seen: &mut HashMap<String, u64>,
    previous: &crate::pins::Pins,
) -> Result<Vec<Session>> {
    let mut pinned = vec![];
    let mut checked = HashMap::new();
    for (mut session, path) in transcripts(provider, home).await? {
        checked.insert(session.key.clone(), session.updated);
        if seen.get(&session.key) == Some(&session.updated) {
            if let Some(pin) = previous.get(&session.key) {
                pinned.push(pin.clone());
            }
            continue;
        }
        if tag(path).await?.eq_ignore_ascii_case("pinned") {
            let id = session.key.split_once(':').unwrap().1;
            let (_, _, cwd, title) = turns(home, id, None, 1).await?;
            session.cwd = cwd;
            session.title = title;
            pinned.push(session);
        }
    }
    let prefix = format!("{provider}:");
    seen.retain(|key, _| !key.starts_with(&prefix));
    seen.extend(checked);
    pinned.sort_by_key(|s| std::cmp::Reverse(s.updated));
    Ok(pinned)
}

pub async fn pin(home: &Path, id: &str, add: bool) -> Result<()> {
    let folder = home.to_owned();
    let session = id.to_owned();
    let path = tokio::task::spawn_blocking(move || transcript(&folder, &session)).await??;
    let current = tag(path).await?;
    let pinned = current.eq_ignore_ascii_case("pinned");
    if pinned == add {
        return Ok(());
    }
    ensure!(
        pinned || current.is_empty(),
        "This Claude conversation already has a tag. Clear it in Claude before pinning."
    );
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
            include_str!("tag.mjs"),
            id,
            if add { "pinned" } else { "" },
        ])
        .kill_on_drop(true);
    let result = timeout(Duration::from_secs(10), command.output())
        .await
        .context("Claude tag update timed out.")?
        .context("Cannot run the Claude SDK. Run install.sh and check Node.js.")?;
    ensure!(result.status.success(), "Could not update the Claude tag.");
    Ok(())
}
