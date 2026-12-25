use crate::{config::Config, turn::Session};
use indexmap::IndexMap;
use serde::Serialize;
use std::{
    collections::HashMap,
    fs,
    path::{Path, PathBuf},
};

#[derive(Serialize)]
pub struct Directory<'a> {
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

pub fn directory<'a>(cfg: &Config, mut sessions: Vec<&'a Session>) -> Directory<'a> {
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
