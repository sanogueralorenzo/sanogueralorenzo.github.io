use crate::Engine;
use notify::{RecursiveMode, Watcher};
use std::{collections::HashSet, sync::Arc, time::Duration};
use tokio::sync::mpsc;
use uuid::Uuid;

pub(crate) struct Observation(tokio::task::JoinHandle<()>);

impl Drop for Observation {
    fn drop(&mut self) {
        self.0.abort();
    }
}

impl Engine {
    pub fn watch_history(self: &Arc<Self>) -> impl Send + use<> {
        let mut current = self.observation.lock();
        if let Some(observation) = current.upgrade() {
            return observation;
        }
        let engine = self.clone();
        let observation = Arc::new(Observation(tokio::spawn(async move {
            engine.observe().await;
        })));
        *current = Arc::downgrade(&observation);
        observation
    }

    async fn observe(&self) {
        let (tx, mut rx) = mpsc::channel(256);
        let mut watchers = vec![];
        for (name, provider) in &self.config.providers {
            let folder = provider.home.join(if provider.codex {
                "sessions"
            } else {
                "projects"
            });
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
        drop(tx);
        while let Some(first) = rx.recv().await {
            tokio::time::sleep(Duration::from_millis(240)).await;
            let mut keys = HashSet::from([first]);
            for _ in 0..rx.len() {
                if let Ok(key) = rx.try_recv() {
                    keys.insert(key);
                }
            }
            if self.store.lock().has_clients() {
                let providers = keys
                    .iter()
                    .filter_map(|key| key.split_once(':').map(|(name, _)| name))
                    .filter(|name| !self.codex.contains_key(*name))
                    .collect::<HashSet<_>>();
                for provider in providers {
                    self.refresh_pins(provider).await;
                }
            }
            {
                let store = self.store.lock();
                keys.retain(|key| !store.threads.get(key).is_some_and(|t| t.owned()));
            }
            if keys.is_empty() {
                continue;
            }
            {
                let mut history = self.paging.lock().await;
                for key in keys {
                    if let Some((provider, _)) = key.split_once(':') {
                        history.dirty.insert(provider.into());
                    }
                    history.seen.remove(&key);
                }
            }
            if self.store.lock().has_clients() {
                self.recent().await;
            }
        }
    }
}
