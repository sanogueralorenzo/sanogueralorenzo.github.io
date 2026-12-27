use crate::{Host, claude, sessions::Store, turn::Session};
use anyhow::{Context, Result, ensure};
use indexmap::IndexMap;
use serde::Serialize;

#[derive(Serialize)]
pub struct Shortcut {
    key: String,
    title: String,
    updated: u64,
    unread: Option<String>,
    project: String,
}

pub type Pins = IndexMap<String, Session>;

impl Store {
    pub fn renamed(&mut self, key: &str, name: &str) {
        let title = crate::turn::title(name);
        if let Some(thread) = self.threads.get_mut(key) {
            thread.session.title.clone_from(&title);
        } else if !self.pins.contains_key(key) {
            return;
        }
        let rev = self.notify();
        for row in self.feed.rows.values_mut().filter(|r| r.key == key) {
            row.revision = rev;
        }
        if let Some(pin) = self.pins.get_mut(key) {
            pin.title = title;
            self.pins_changed = rev;
        }
    }

    pub fn shortcuts(&self, config: &crate::Config) -> Vec<Shortcut> {
        self.pins
            .values()
            .map(|pin| Shortcut {
                key: pin.key.clone(),
                title: pin.title.clone(),
                updated: pin.updated,
                unread: pin.unread.clone(),
                project: config.project_label(&pin.cwd).0.into(),
            })
            .collect()
    }
}

impl Host {
    pub async fn refresh_all_pins(&self) {
        for provider in self.config.providers.keys() {
            self.refresh_pins(provider).await;
        }
    }

    pub async fn refresh_pins(&self, provider: &str) {
        if let Err(error) = self.sync_pins(provider, None).await {
            eprintln!("Could not load {provider} pins: {error}");
        }
    }

    async fn sync_pins(&self, provider: &str, change: Option<(&str, bool)>) -> Result<()> {
        let mut seen = self.pin_sync.lock().await;
        let pins = if let Some(api) = self.codex.get(provider) {
            if let Some((id, add)) = change {
                api.pin(id, add).await?;
            }
            api.pins().await?
        } else {
            let home = &self
                .config
                .providers
                .get(provider)
                .context("Provider unavailable.")?
                .home;
            if let Some((id, add)) = change {
                seen.remove(&format!("{provider}:{id}"));
                claude::pin(home, id, add).await?;
            }
            claude::pins(provider, home, &mut seen).await?
        };
        let prefix = format!("{provider}:");
        let mut store = self.store.lock();
        if store
            .pins
            .values()
            .filter(|p| p.key.starts_with(&prefix))
            .ne(&pins)
        {
            store.pins.retain(|k, _| !k.starts_with(&prefix));
            store
                .pins
                .extend(pins.into_iter().map(|p| (p.key.clone(), p)));
            store.pins_changed = store.notify();
        }
        Ok(())
    }

    pub async fn pin(&self, id: &str, add: bool) -> Result<Vec<Shortcut>> {
        let key = {
            let store = self.store.lock();
            if add {
                store.feed.row(id)?.key.clone()
            } else {
                ensure!(
                    store.pins.contains_key(id),
                    "This conversation is no longer pinned."
                );
                id.to_owned()
            }
        };
        let (provider, thread) = key.split_once(':').context("Missing provider.")?;
        self.sync_pins(provider, Some((thread, add))).await?;
        let store = self.store.lock();
        ensure!(
            store.pins.contains_key(&key) == add,
            "Pin change not confirmed by the provider."
        );
        Ok(store.shortcuts(&self.config))
    }
}
