use super::history::{message, transcript, transcripts};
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

pub type Catalog = HashMap<String, (Session, String)>;

async fn inspect(path: PathBuf, mut session: Session) -> Result<(Session, String)> {
    tokio::task::spawn_blocking(move || {
        let mut reader = BufReader::new(File::open(path)?);
        let mut tag = String::new();
        let mut line = String::new();
        while reader.read_line(&mut line)? != 0 {
            if (line.contains("\"tag\"")
                || line.contains("\"customTitle\"")
                || line.contains("\"aiTitle\"")
                || (session.title.is_empty() || session.cwd.is_empty())
                    && line.contains("\"user\""))
                && let Ok(entry) = serde_json::from_str::<serde_json::Value>(&line)
            {
                if entry["type"] == "tag" {
                    tag = entry["tag"].as_str().unwrap_or_default().to_owned();
                } else {
                    message(&entry, &mut session.title, &mut session.cwd);
                }
            }
            line.clear();
        }
        Ok((session, tag))
    })
    .await?
}

async fn select(
    provider: &str,
    home: &Path,
    catalog: &mut Catalog,
    include: impl Fn(&Session, &str) -> bool,
) -> Result<Vec<Session>> {
    let mut selected = vec![];
    let mut checked = HashMap::new();
    for (session, path) in transcripts(provider, home).await? {
        let key = session.key.clone();
        let (session, tag) = match catalog.remove(&key) {
            Some((cached, tag)) if cached.updated == session.updated => (cached, tag),
            _ => inspect(path, session).await?,
        };
        if include(&session, &tag) {
            selected.push(session.clone());
        }
        checked.insert(key, (session, tag));
    }
    let prefix = format!("{provider}:");
    catalog.retain(|key, _| !key.starts_with(&prefix));
    catalog.extend(checked);
    Ok(selected)
}

pub async fn directory(
    provider: &str,
    home: &Path,
    catalog: &mut Catalog,
    since: u64,
) -> Result<Vec<Session>> {
    select(provider, home, catalog, |s, _| {
        s.updated > since && !s.title.is_empty()
    })
    .await
}

pub async fn pins(provider: &str, home: &Path, catalog: &mut Catalog) -> Result<Vec<Session>> {
    let mut pinned = select(provider, home, catalog, |_, tag| {
        tag.eq_ignore_ascii_case("pinned")
    })
    .await?;
    pinned.sort_by_key(|s| std::cmp::Reverse(s.updated));
    Ok(pinned)
}

pub async fn pin(home: &Path, id: &str, add: bool) -> Result<()> {
    let folder = home.to_owned();
    let session = id.to_owned();
    let path = tokio::task::spawn_blocking(move || transcript(&folder, &session)).await??;
    let (_, current) = inspect(path, Session::default()).await?;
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
