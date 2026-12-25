use crate::{Host, claude, sessions::Store, turn::Session};
use anyhow::{Context, Result, ensure};
use indexmap::IndexMap;
use serde_json::{Value, json};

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

    pub fn shortcuts(&self, config: &crate::Config) -> Vec<Value> {
        self.pins.values().map(|pin| {
            json!({"key":pin.key,"title":pin.title,"project":config.project_name(&pin.cwd)})
        }).collect()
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
            let previous = self.store.lock().pins.clone();
            claude::pins(provider, home, &mut seen, &previous).await?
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

    pub async fn pin_preview(&self, key: &str) -> Result<Value> {
        {
            let store = self.store.lock();
            store
                .pins
                .get(key)
                .context("This conversation is no longer pinned.")?;
            if let Some(id) = store.feed.latest.get(key) {
                let row = store.feed.row(id)?;
                if !row.answer.is_empty() || !row.text.is_empty() {
                    return Ok(preview(&row.answer, &row.text));
                }
            }
        }
        let (provider, id) = key.split_once(':').context("Missing provider.")?;
        let turn = if let Some(api) = self.codex.get(provider) {
            api.read(id).await?
        } else {
            let config = self
                .config
                .providers
                .get(provider)
                .context("Provider unavailable.")?;
            crate::claude::turns(&config.home, id, None, 1)
                .await?
                .0
                .pop()
        }
        .context("Conversation unavailable.")?;
        Ok(preview(&turn.answer, &turn.question))
    }

    pub async fn pin(&self, id: &str, add: bool) -> Result<Value> {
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
        Ok(json!({"pins":store.shortcuts(&self.config)}))
    }
}

fn preview(answer: &str, question: &str) -> Value {
    let text = if answer.is_empty() { question } else { answer };
    json!({"text":text.chars().take(400).collect::<String>()})
}
