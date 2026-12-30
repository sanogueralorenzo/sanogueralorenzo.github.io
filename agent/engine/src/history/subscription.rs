use crate::Engine;
use anyhow::Result;
use std::sync::Arc;

pub struct Subscription {
    host: Arc<Engine>,
    key: String,
}

impl Subscription {
    pub fn key(&self) -> &str {
        &self.key
    }
}

impl Drop for Subscription {
    fn drop(&mut self) {
        let mut store = self.host.store.lock();
        let Some(count) = store.history.subscribers.get_mut(&self.key) else {
            return;
        };
        *count -= 1;
        if *count > 0 {
            return;
        }
        store.history.subscribers.remove(&self.key);
        if let Some(thread) = store.threads.get_mut(&self.key) {
            thread.release_activity();
        }
        if let Some(id) = store.history.latest.get(&self.key).cloned() {
            store.history.rows[&id].unload();
        }
    }
}

impl Engine {
    pub async fn subscribe(self: &Arc<Self>, key: &str) -> Result<Subscription> {
        *self
            .store
            .lock()
            .history
            .subscribers
            .entry(key.into())
            .or_default() += 1;
        let subscription = Subscription {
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
                    return Ok(subscription);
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
        Ok(subscription)
    }
}
