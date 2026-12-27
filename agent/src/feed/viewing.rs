use crate::Host;
use anyhow::Result;
use std::sync::Arc;

pub(super) struct Viewing {
    host: Arc<Host>,
    pub(super) key: String,
}

impl Drop for Viewing {
    fn drop(&mut self) {
        let mut store = self.host.store.lock();
        if let Some(count) = store.feed.viewers.get_mut(&self.key) {
            *count -= 1;
            if *count == 0 {
                store.feed.viewers.remove(&self.key);
                if let Some(thread) = store.threads.get_mut(&self.key) {
                    thread.release_activity();
                }
                if let Some(id) = store.feed.latest.get(&self.key).cloned() {
                    store.feed.rows[&id].unload();
                }
            }
        }
    }
}

impl Host {
    pub(super) async fn view_chat(self: &Arc<Self>, key: &str) -> Result<Viewing> {
        let key = key.to_owned();
        *self
            .store
            .lock()
            .feed
            .viewers
            .entry(key.clone())
            .or_default() += 1;
        let view = Viewing {
            host: self.clone(),
            key,
        };
        let key = view.key.as_str();
        self.open_chat(key).await?;
        if let Some((name, id)) = key.split_once(':')
            && let Some(api) = self.codex.get(name)
        {
            let (goal, queue) = {
                let store = self.store.lock();
                let thread = &store.threads[key];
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
