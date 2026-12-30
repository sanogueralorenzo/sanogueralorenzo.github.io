use super::history::{Entry, message, transcript, transcripts};
use crate::turn::Session;
use anyhow::{Result, ensure};
use indexmap::IndexMap;
use std::{
    collections::HashMap,
    fs::File,
    io::{BufRead, BufReader},
    path::{Path, PathBuf},
};

type Entries = IndexMap<String, (Session, String)>;

#[derive(Default)]
pub struct Catalog {
    active: HashMap<String, Entries>,
    archived: HashMap<String, Entries>,
}

impl Catalog {
    pub fn remove(&mut self, key: &str) {
        if let Some((name, _)) = key.split_once(':')
            && let Some(entries) = self.active.get_mut(name)
        {
            entries.shift_remove(key);
        }
    }

    pub fn session(&self, provider: &str, key: &str) -> Option<Session> {
        self.active.get(provider)?.get(key).map(|(s, _)| s.clone())
    }

    pub async fn page(
        &mut self,
        provider: &str,
        home: &Path,
        after: Option<&(u64, String)>,
        count: usize,
    ) -> Result<Vec<Session>> {
        if !self.active.contains_key(provider) {
            pins(provider, home, self).await?;
        }
        let entries = &self.active[provider];
        let start = after.map_or(0, |(time, key)| {
            entries
                .as_slice()
                .partition_point(|k, (s, _)| (s.updated, k) >= (*time, key))
        });
        Ok(entries[start..]
            .values()
            .map(|(s, _)| s)
            .filter(|s| !s.title.is_empty())
            .take(count)
            .cloned()
            .collect())
    }
}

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
    let index = if archived {
        &mut catalog.archived
    } else {
        &mut catalog.active
    };
    let files = transcripts(provider, home, archived).await?;
    let mut cached = index.remove(provider).unwrap_or_default();
    let mut checked = Entries::with_capacity(files.len());
    for (session, path) in files {
        let key = session.key.clone();
        let (session, tag) = match cached.swap_remove(&key) {
            Some((cached, tag)) if cached.updated == session.updated => (cached, tag),
            _ => inspect(path, session).await?,
        };
        if include(&session, &tag) {
            selected.push(session.clone());
        }
        checked.insert(key, (session, tag));
    }
    if !archived {
        checked.sort_unstable_by(|a, (x, _), b, (y, _)| (y.updated, b).cmp(&(x.updated, a)));
    }
    index.insert(provider.to_owned(), checked);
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
