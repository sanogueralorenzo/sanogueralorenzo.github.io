use crate::{Engine, claude};
use anyhow::{Context, Result, ensure};
use serde_json::json;
use std::sync::Arc;
use uuid::Uuid;

impl Engine {
    pub async fn check_archive(&self, key: &str, updated: u64) -> Result<()> {
        let (provider, id) = key.split_once(':').context("Missing provider.")?;
        let latest = if let Some(api) = self.codex.get(provider) {
            let session = api.session(id).await?;
            ensure!(
                !session.busy,
                "Finish this conversation’s pending work before archiving."
            );
            session.updated
        } else {
            let config = self
                .config
                .providers
                .get(provider)
                .context("Provider unavailable.")?;
            claude::updated(&config.home, id).await?
        };
        ensure!(
            latest == updated,
            "Conversation changed. Open it before archiving."
        );
        Ok(())
    }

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
            self.pin_sync.lock().await.remove(key);
        }
        if archive {
            let mut history = self.paging.lock().await;
            history.pending.shift_remove(key);
            history.seen.remove(key);
            history.dirty.insert(provider.into());
            let mut store = self.store.lock();
            store.history.latest.shift_remove(key);
            store.history.rows.retain(|_, row| row.key != key);
            store.history.cursors.remove(key);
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
