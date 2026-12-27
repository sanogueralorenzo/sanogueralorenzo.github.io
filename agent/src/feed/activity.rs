use crate::Host;
use notify::{RecursiveMode, Watcher};
use std::{collections::HashSet, sync::Arc, time::Duration};
use tokio::sync::mpsc;
use uuid::Uuid;

impl Host {
    pub fn observe(self: &Arc<Self>) {
        let (tx, mut rx) = mpsc::channel(256);
        let mut watchers = vec![];
        for (name, provider) in &self.config.providers {
            let folder = provider.home.join(if provider.codex {
                "sessions"
            } else {
                "projects"
            });
            if provider.home.is_dir() && !folder.exists() {
                let _ = std::fs::create_dir(&folder);
            }
            let Ok(root) = folder.canonicalize() else {
                continue;
            };
            let provider = name.clone();
            let watched = root.clone();
            let sender = tx.clone();
            let Ok(mut watcher) =
                notify::recommended_watcher(move |event: notify::Result<notify::Event>| {
                    let Ok(event) = event else { return };
                    if event.kind.is_access() {
                        return;
                    }
                    for path in event.paths {
                        if path.extension().is_none_or(|e| e != "jsonl") {
                            continue;
                        }
                        let Some(stem) = path.file_stem().and_then(|s| s.to_str()) else {
                            continue;
                        };
                        let Some(id) = stem
                            .get(stem.len().saturating_sub(36)..)
                            .and_then(|id| Uuid::parse_str(id).ok())
                        else {
                            continue;
                        };
                        if !stem.starts_with("rollout-")
                            && (stem.len() != 36
                                || path.parent().and_then(|p| p.parent())
                                    != Some(watched.as_path()))
                        {
                            continue;
                        }
                        let _ = sender.blocking_send(format!("{provider}:{id}"));
                    }
                })
            else {
                continue;
            };
            if watcher.watch(&root, RecursiveMode::Recursive).is_ok() {
                watchers.push(watcher);
            }
        }
        let host = self.clone();
        tokio::spawn(async move {
            let _watchers = watchers;
            while let Some(first) = rx.recv().await {
                tokio::time::sleep(Duration::from_millis(240)).await;
                let mut keys = HashSet::from([first]);
                for _ in 0..rx.len() {
                    if let Ok(key) = rx.try_recv() {
                        keys.insert(key);
                    }
                }
                if host.store.lock().has_clients() {
                    let providers = keys
                        .iter()
                        .filter_map(|key| key.split_once(':').map(|(name, _)| name))
                        .filter(|name| !host.codex.contains_key(*name))
                        .collect::<HashSet<_>>();
                    for provider in providers {
                        host.refresh_pins(provider).await;
                    }
                }
                {
                    let store = host.store.lock();
                    keys.retain(|key| !store.threads.get(key).is_some_and(|t| t.owned()));
                }
                if keys.is_empty() {
                    continue;
                }
                {
                    let mut history = host.paging.lock().await;
                    for key in keys {
                        if let Some((provider, _)) = key.split_once(':') {
                            history.dirty.insert(provider.into());
                        }
                        history.seen.remove(&key);
                    }
                }
                if host.store.lock().has_clients() {
                    host.recent().await;
                }
            }
        });
    }
}
