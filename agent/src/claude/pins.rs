use super::history::{Entry, message, transcript, transcripts};
use crate::turn::Session;
use anyhow::{Result, ensure};
use std::{
    collections::HashMap,
    fs::File,
    io::{BufRead, BufReader},
    path::{Path, PathBuf},
};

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
                && let Ok(entry) = serde_json::from_str::<Entry>(&line)
            {
                if entry.kind == "tag" {
                    tag = entry.tag.unwrap_or_default();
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
    archived: bool,
    include: impl Fn(&Session, &str) -> bool,
) -> Result<Vec<Session>> {
    let mut selected = vec![];
    let mut checked = HashMap::new();
    for (session, path) in transcripts(provider, home, archived).await? {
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
    if !archived {
        catalog.retain(|key, _| !key.starts_with(&prefix));
    }
    catalog.extend(checked);
    Ok(selected)
}

pub async fn directory(
    provider: &str,
    home: &Path,
    catalog: &mut Catalog,
    since: u64,
    archived: bool,
) -> Result<Vec<Session>> {
    select(provider, home, catalog, archived, |s, _| {
        s.updated > since && !s.title.is_empty()
    })
    .await
}

pub async fn pins(provider: &str, home: &Path, catalog: &mut Catalog) -> Result<Vec<Session>> {
    let mut pinned = select(provider, home, catalog, false, |_, tag| {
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
    super::update(home, id, if add { "pinned" } else { "" }).await
}
