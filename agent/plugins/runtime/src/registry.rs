use crate::process;
use agent_engine::Storage;
use agent_plugin_sdk::Hook;
use anyhow::{Context, Result, bail, ensure};
use notify::{RecommendedWatcher, RecursiveMode, Watcher};
use serde::{Deserialize, Serialize};
use std::{
    collections::{BTreeMap, BTreeSet},
    path::{Path, PathBuf},
};
use tokio::sync::watch;

const FILE: &str = "plugins.json";
pub const USAGE: &str = "Use agent plugin install <name>, remove <name>, list or reload.";

#[derive(Default, Deserialize, Serialize, PartialEq)]
struct Subscribers {
    revision: u64,
    names: BTreeSet<String>,
}

#[derive(Default, Deserialize, Serialize, PartialEq)]
pub struct Registry(BTreeMap<Hook, Subscribers>);

pub fn directory(home: &Path) -> PathBuf {
    home.join(".local/lib/agent/plugins")
}

fn valid(name: &str) -> bool {
    !name.is_empty()
        && name
            .bytes()
            .all(|c| c.is_ascii_lowercase() || c.is_ascii_digit() || c == b'-')
}

impl Registry {
    pub(crate) fn subscribers(&self, hook: Hook) -> impl Iterator<Item = &str> {
        self.0
            .get(&hook)
            .into_iter()
            .flat_map(|s| &s.names)
            .filter(|name| valid(name))
            .map(String::as_str)
    }

    pub(crate) fn version(&self, hook: Hook) -> u64 {
        self.0
            .get(&hook)
            .filter(|s| !s.names.is_empty())
            .map_or(0, |s| s.revision)
    }

    fn installed(&self) -> BTreeSet<String> {
        self.0
            .values()
            .flat_map(|s| s.names.iter().cloned())
            .collect()
    }

    fn remove(&mut self, name: &str) {
        for subscribers in self.0.values_mut() {
            if subscribers.names.remove(name) {
                subscribers.revision += 1;
            }
        }
    }

    async fn install(&mut self, directory: &Path, name: &str) -> Result<()> {
        ensure!(valid(name), "Invalid plugin name.");
        let hooks = process::describe(&directory.join(name))
            .await
            .with_context(|| format!("Cannot load plugin {name} from {}", directory.display()))?;
        self.remove(name);
        for hook in hooks {
            let subscribers = self.0.entry(hook).or_default();
            subscribers.names.insert(name.to_owned());
            subscribers.revision += 1;
        }
        Ok(())
    }
}

pub async fn manage(home: &Path, args: &[String]) -> Result<()> {
    let storage = Storage::new(home)?;
    let directory = directory(home);
    let lock = std::fs::File::options()
        .create(true)
        .append(true)
        .open(storage.dir.join("plugins.lock"))?;
    lock.lock()?;
    let mut registry: Registry = storage.read(FILE)?;
    let installed = registry.installed();
    match args {
        [action] if action == "list" => {
            if installed.is_empty() {
                println!("No plugins installed.");
            }
            for name in installed {
                println!("{name}");
            }
            return Ok(());
        }
        [action, name] if action == "install" => registry.install(&directory, name).await?,
        [action, name] if action == "remove" => {
            ensure!(installed.contains(name), "Plugin not installed.");
            registry.remove(name);
        }
        [action] if action == "reload" => {
            for name in installed {
                registry.install(&directory, &name).await?;
            }
        }
        _ => bail!(USAGE),
    }
    storage.write(FILE, registry)?;
    println!("Plugin configuration updated.");
    Ok(())
}

pub fn observe(storage: Storage, updates: watch::Sender<Registry>) -> Result<RecommendedWatcher> {
    let dir = storage.dir.clone();
    let reload = move || match storage.read::<Registry>(FILE) {
        Ok(next) => {
            updates.send_if_modified(|current| {
                if *current == next {
                    return false;
                }
                *current = next;
                true
            });
        }
        Err(e) => eprintln!("Could not load plugins: {e}"),
    };
    let changed = reload.clone();
    let watcher = notify::recommended_watcher(move |event: notify::Result<notify::Event>| {
        if let Ok(event) = event
            && !event.kind.is_access()
            && event
                .paths
                .iter()
                .any(|path| path.file_name().is_some_and(|s| s == FILE))
        {
            changed();
        }
    })
    .and_then(|mut watcher| {
        watcher.watch(&dir, RecursiveMode::NonRecursive)?;
        Ok(watcher)
    });
    reload();
    Ok(watcher?)
}
