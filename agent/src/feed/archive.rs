use crate::{Host, claude};
use anyhow::{Context, Result, ensure};
use serde_json::json;
use std::sync::Arc;
use uuid::Uuid;

impl Host {
    pub async fn archive(self: &Arc<Self>, key: &str, archive: bool) -> Result<()> {
        let _guard = self.lock(key.to_owned())?;
        let (provider, id) = key.split_once(':').context("Missing provider.")?;
        Uuid::parse_str(id).context("Invalid session.")?;
        if archive {
            let store = self.store.lock();
            let thread = store
                .threads
                .get(key)
                .context("Conversation unavailable.")?;
            ensure!(
                !thread.watching()
                    && !thread.turn.as_ref().is_some_and(|turn| turn.queued)
                    && thread.recovery.is_none(),
                "Finish this conversation’s pending work before archiving."
            );
        }
        let action = if archive { "archive" } else { "unarchive" };
        if let Some(api) = self.codex.get(provider) {
            ensure!(
                !api.voice.connected_to(id),
                "End the voice call before archiving."
            );
            api.execute(&format!("thread/{action}"), json!({"threadId":id}))
                .await?;
        } else {
            let config = self
                .config
                .providers
                .get(provider)
                .context("Provider unavailable.")?;
            claude::update(&config.home, id, action).await?;
        }
        if archive {
            let mut history = self.paging.lock().await;
            history.pending.remove(key);
            history.seen.remove(key);
            history.dirty.insert(provider.into());
            let mut store = self.store.lock();
            store.feed.latest.shift_remove(key);
            store.feed.rows.retain(|_, row| row.key != key);
            store.feed.cursors.remove(key);
            store.threads.remove(key);
            let revision = store.notify();
            if store.pins.shift_remove(key).is_some() {
                store.pins_changed = revision;
            }
            let host = self.clone();
            tokio::spawn(async move { host.recent().await });
        } else {
            self.open_chat(key).await?;
            self.refresh_pins(provider).await;
        }
        Ok(())
    }
}
