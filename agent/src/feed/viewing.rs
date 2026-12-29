use super::Row;
use crate::{Host, sessions::Store, turn::Thread};
use anyhow::Result;
use std::sync::Arc;

pub(super) enum View {
    Latest,
    New,
    Open(Viewing),
    Unavailable,
}

impl View {
    pub(super) fn selected<'a>(&self, store: &'a Store) -> Option<(&'a Row, &'a Thread)> {
        let Self::Open(view) = self else { return None };
        let id = store.feed.latest.get(&view.key)?;
        Some((&store.feed.rows[id], &store.threads[&view.key]))
    }

    pub(super) async fn select(host: &Arc<Host>, session: Option<&str>) -> Self {
        match session {
            None => Self::Latest,
            Some("") => Self::New,
            Some(key) => match host.view_chat(key).await {
                Ok(view) => Self::Open(view),
                Err(_) => Self::Unavailable,
            },
        }
    }
}

pub(super) struct Viewing {
    host: Arc<Host>,
    key: String,
}

impl Drop for Viewing {
    fn drop(&mut self) {
        let mut store = self.host.store.lock();
        let Some(count) = store.feed.viewers.get_mut(&self.key) else {
            return;
        };
        *count -= 1;
        if *count > 0 {
            return;
        }
        store.feed.viewers.remove(&self.key);
        if let Some(thread) = store.threads.get_mut(&self.key) {
            thread.release_activity();
        }
        if let Some(id) = store.feed.latest.get(&self.key).cloned() {
            store.feed.rows[&id].unload();
        }
    }
}

impl Host {
    async fn view_chat(self: &Arc<Self>, key: &str) -> Result<Viewing> {
        *self
            .store
            .lock()
            .feed
            .viewers
            .entry(key.into())
            .or_default() += 1;
        let view = Viewing {
            host: self.clone(),
            key: key.into(),
        };
        self.open_chat(key).await?;
        if let Some((name, id)) = key.split_once(':')
            && let Some(api) = self.codex.get(name)
        {
            let (goal, queue) = {
                let store = self.store.lock();
                let Some(thread) = store.threads.get(key) else {
                    return Ok(view);
                };
                (
                    thread.goal_status.is_some() && thread.goal.is_none(),
                    thread
                        .turn
                        .as_ref()
                        .is_some_and(|turn| turn.queued && turn.queue.is_none()),
                )
            };
            if goal {
                let current = api.goal(id).await?;
                if let Some(thread) = self.store.lock().threads.get_mut(key)
                    && thread.goal.is_none()
                    && thread.goal_status.is_some()
                {
                    thread.set_goal(current);
                }
            }
            if queue {
                let items = api.queue(id).await?;
                if let Some(turn) = self
                    .store
                    .lock()
                    .threads
                    .get_mut(key)
                    .and_then(|t| t.turn.as_mut())
                    && turn.queued
                    && turn.queue.is_none()
                {
                    turn.set_queue(items);
                }
            }
        }
        Ok(view)
    }
}
