use crate::{Host, sessions::Info};
use crate::{config::Config, turn::Session};
use anyhow::Result;
use indexmap::IndexMap;
use serde::Serialize;
use std::sync::Arc;
use std::{
    collections::HashMap,
    fs,
    path::{Path, PathBuf},
};

#[derive(Serialize)]
struct Directory<'a> {
    latest: Vec<Row<'a>>,
    pinned: Vec<Row<'a>>,
    projects: Vec<Project<'a>>,
    other: Vec<Row<'a>>,
}

#[derive(Serialize)]
struct Project<'a> {
    id: PathBuf,
    name: String,
    sessions: Vec<Row<'a>>,
}

#[derive(Serialize, Clone)]
struct Row<'a> {
    key: &'a str,
    title: &'a str,
    busy: bool,
    waiting: bool,
    updated: u64,
    #[serde(skip_serializing_if = "Option::is_none")]
    project: Option<String>,
}

enum Folder {
    Project(PathBuf),
    Other,
    Missing,
}

fn group(cfg: &Config, cwd: &Path) -> Folder {
    if cwd == cfg.home {
        return Folder::Project(cfg.home.clone());
    }
    for folder in cwd.ancestors().take_while(|p| *p != cfg.home) {
        if cfg.roots.contains(folder) && folder.is_dir() {
            return Folder::Project(folder.to_owned());
        }
        let marker = folder.join(".git");
        if let Ok(meta) = marker.metadata() {
            if meta.is_file()
                && meta.len() < 4096
                && let Ok(info) = fs::read_to_string(marker)
                && let Some(target) = info.lines().next().and_then(|s| s.strip_prefix("gitdir: "))
                && let Ok(path) = folder.join(target).canonicalize()
            {
                for root in &cfg.roots {
                    if path.starts_with(root.join(".git/worktrees")) {
                        return Folder::Project(root.clone());
                    }
                }
            }
            return Folder::Other;
        }
    }
    if cwd.is_dir() {
        Folder::Other
    } else {
        Folder::Missing
    }
}

fn name(cfg: &Config, id: &Path, groups: &IndexMap<PathBuf, Vec<Row<'_>>>) -> String {
    if id == cfg.home {
        return "Home".into();
    }
    let repo = groups
        .keys()
        .filter(|p| **p != cfg.home && **p != id && id.starts_with(p))
        .max()
        .map_or(id, PathBuf::as_path);
    let Some(mut base) = repo.parent() else {
        return "Root".into();
    };
    loop {
        let label = id.strip_prefix(base).unwrap_or(id);
        if base == cfg.home
            || !groups.keys().any(|p| p != id && p.ends_with(label))
            || base.parent().is_none()
        {
            return label.to_string_lossy().into_owned();
        }
        base = base.parent().unwrap();
    }
}

fn directory<'a>(cfg: &Config, mut sessions: Vec<&'a Session>) -> Directory<'a> {
    sessions.sort_unstable_by(|a, b| (b.updated, &b.key).cmp(&(a.updated, &a.key)));
    let (mut latest, mut pinned, mut other) = (vec![], vec![], vec![]);
    let mut groups = IndexMap::<PathBuf, Vec<Row<'_>>>::new();
    let mut folders = HashMap::new();
    for s in sessions {
        let cwd = Path::new(&s.cwd);
        if !cwd.is_absolute() {
            continue;
        }
        let folder = folders.entry(cwd).or_insert_with(|| group(cfg, cwd));
        if matches!(folder, Folder::Missing) && !s.pinned {
            continue;
        }
        let mut item = Row {
            key: &s.key,
            title: &s.title,
            busy: s.busy,
            waiting: s.waiting,
            updated: s.updated,
            project: None,
        };
        if latest.len() < 3 {
            latest.push(item.clone())
        }
        let path = if let Folder::Project(root) = folder {
            let items = groups.entry(root.clone()).or_default();
            if !s.pinned {
                items.push(item);
                continue;
            }
            root.as_path()
        } else {
            cwd
        };
        item.project = Some(
            if path == cfg.home {
                "Home"
            } else {
                path.file_name().and_then(|n| n.to_str()).unwrap_or("Root")
            }
            .into(),
        );
        if s.pinned {
            pinned.push(item)
        } else {
            other.push(item)
        }
    }
    for root in &cfg.roots {
        if root.is_dir() {
            groups.entry(root.clone()).or_default();
        }
    }
    let names: Vec<_> = groups.keys().map(|id| name(cfg, id, &groups)).collect();
    let projects = groups
        .into_iter()
        .zip(names)
        .map(|((id, sessions), name)| Project { id, name, sessions })
        .collect();
    Directory {
        latest,
        pinned,
        projects,
        other,
    }
}

#[derive(Serialize)]
struct Home<'a> {
    #[serde(flatten)]
    info: Info<'a>,
    version: u64,
    #[serde(skip_serializing_if = "Option::is_none")]
    home: Option<Directory<'a>>,
    watching: bool,
}

impl Host {
    pub async fn home(self: &Arc<Self>, previous: u64) -> Result<(String, u64, bool)> {
        let host = self.clone();
        tokio::task::spawn_blocking(move || {
            let (info, version, watching, sessions) = {
                let store = host.store.lock();
                let sessions = (store.version != previous).then(|| {
                    store
                        .threads
                        .values()
                        .map(|t| &t.session)
                        .filter(|s| store.online(s))
                        .cloned()
                        .collect::<Vec<_>>()
                });
                let mut watching = false;
                for t in store
                    .threads
                    .values()
                    .filter(|t| t.managed() && store.online(&t.session))
                {
                    anyhow::ensure!(!t.needs_sync(), "Reconnecting to Codex.");
                    watching = true;
                }
                (host.info(&store), store.version, watching, sessions)
            };
            let home = sessions
                .as_ref()
                .map(|sessions| directory(&host.config, sessions.iter().collect()));
            let json = serde_json::to_string(&Home {
                info,
                version,
                home,
                watching,
            })?;
            Ok((json, version, watching))
        })
        .await?
    }
}
