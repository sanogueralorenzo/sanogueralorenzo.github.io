use crate::{Host, sessions::Store};
use anyhow::{Context, Result};
use serde::{Deserialize, de::IgnoredAny};
use serde_json::json;

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
pub(super) struct ReadState {
    first_unread: Option<IgnoredAny>,
    revision: String,
}

impl ReadState {
    pub(super) fn unread(self) -> Option<String> {
        self.first_unread.map(|_| self.revision)
    }
}

impl Store {
    pub fn set_unread(&mut self, key: &str, revision: Option<String>) {
        if let Some(pin) = self.pins.get_mut(key)
            && pin.unread != revision
        {
            pin.unread.clone_from(&revision);
            self.pins_changed = self.notify();
        }
        if let Some(thread) = self.threads.get_mut(key)
            && thread.session.unread != revision
        {
            thread.session.unread = revision;
            let changed = self.notify();
            if let Some(id) = self.feed.latest.get(key) {
                self.feed.rows[id].revision = changed;
            }
        }
    }
}

impl Host {
    pub async fn mark_read(&self, key: &str, revision: &str) -> Result<()> {
        let (provider, id) = key.split_once(':').context("Missing thread.")?;
        let api = self.codex.get(provider).context("Provider unavailable.")?;
        api.execute(
            "thread/readState/update",
            json!({"threadId":id,"operation":{"type":"read"},"expectedRevision":revision}),
        )
        .await
    }
}
