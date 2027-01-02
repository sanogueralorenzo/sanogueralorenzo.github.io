use crate::{
    Registry, Runtime,
    process::{Scope, invoke},
};
use agent_engine::{Engine, Exchange, State, Store, Thread};
use agent_plugin_sdk::{Contribution, Event, Hook};
use anyhow::Result;
use indexmap::IndexMap;
use std::sync::Arc;
use tokio::sync::{Mutex, OnceCell};

type Entry = Arc<OnceCell<Option<String>>>;
pub(super) type Cache = Mutex<IndexMap<(u64, String, String), Entry>>;

impl Registry {
    pub fn suggestion_version(&self) -> u64 {
        self.version(Hook::ComposerSuggestion)
    }
}

pub fn can_suggest(row: &Exchange, thread: &Thread) -> bool {
    row.status(Some(thread)) == State::Ready
        && (!row.loaded() || !row.body().answer.is_empty())
        && !thread.session.busy
        && thread.recovery.is_none()
        && !thread.has_queued_messages()
        && !thread.has_active_goal()
}

fn current<'a>(store: &'a Store, request: &str) -> Option<&'a Exchange> {
    let row = store.exchange(request)?;
    let thread = store.thread(&row.key)?;
    (store.subscribed(&row.key) && store.latest(&row.key)?.id == row.id && can_suggest(row, thread))
        .then_some(row)
}

impl Runtime {
    pub async fn suggestion(&self, engine: &Engine, request: &str) -> Option<String> {
        let row = engine.read(|store| current(store, request).cloned())?;
        let mut changes = self.changes();
        let version = changes.borrow_and_update().suggestion_version();
        if version == 0 {
            return None;
        }
        let entry = {
            let mut cache = self.suggestions.lock().await;
            let key = (version, row.key.clone(), row.turn.clone());
            let entry = cache.entry(key).or_default().clone();
            if cache.len() > 64 {
                cache.shift_remove_index(0);
            }
            entry
        };
        let text = tokio::select! {
            biased;
            _ = changes.wait_for(|r| r.suggestion_version() != version) => return None,
            result = entry.get_or_try_init(|| self.suggest(engine, &row)) => result.ok()?,
        };
        let valid = engine
            .read(|store| current(store, request).is_some_and(|latest| latest.turn == row.turn));
        if valid { text.clone() } else { None }
    }

    async fn suggest(&self, engine: &Engine, row: &Exchange) -> Result<Option<String>> {
        let paths: Vec<_> = self
            .registry
            .borrow()
            .subscribers(Hook::ComposerSuggestion)
            .map(|name| self.directory.join(name))
            .collect();
        let mut failed = false;
        for path in paths {
            let event = Event::ComposerSuggestion {
                codex: row.is_codex(),
            };
            match invoke(&path, event, Scope::Chat(engine, row)).await {
                Ok(Contribution::Suggestion(text)) if !text.trim().is_empty() => {
                    return Ok(Some(text));
                }
                Err(error) => {
                    eprintln!("Plugin {} failed: {error}", path.display());
                    failed = true;
                }
                _ => {}
            }
        }
        anyhow::ensure!(!failed, "Suggestion unavailable.");
        Ok(None)
    }
}
