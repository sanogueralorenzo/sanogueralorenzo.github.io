use crate::{Host, sessions::Store};
use anyhow::{Context, Result};
use indexmap::IndexMap;
use serde::{Deserialize, Serialize};
use serde_json::{Value, json};

#[derive(Clone, Serialize, Deserialize)]
pub struct Pin {
    pub title: String,
    pub cwd: String,
}

pub type Pins = IndexMap<String, Pin>;

impl Store {
    pub fn renamed(&mut self, key: &str, access: &crate::access::Access) {
        let rev = self.notify();
        for row in self.feed.rows.values_mut().filter(|r| r.key == key) {
            row.revision = rev;
        }
        if let Some(pin) = self.pins.get_mut(key) {
            pin.title.clone_from(&self.threads[key].session.title);
            self.pins_changed = rev;
            let _ = access.write("pins.json", &self.pins);
        }
    }

    pub fn shortcuts(&self, config: &crate::Config) -> Vec<Value> {
        self.pins
            .iter()
            .rev()
            .map(|(key, pin)| {
                let title = self
                    .threads
                    .get(key)
                    .map_or(&pin.title, |t| &t.session.title);
                json!({"key":key,"title":title,"project":config.project_name(&pin.cwd)})
            })
            .collect()
    }
}

impl Host {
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

    pub fn pin(&self, id: &str, add: bool) -> Result<Value> {
        let mut store = self.store.lock();
        let mut pins = store.pins.clone();
        if add {
            let row = store.feed.row(id)?;
            let session = &store
                .threads
                .get(&row.key)
                .context("Conversation unavailable.")?
                .session;
            pins.insert(
                row.key.clone(),
                Pin {
                    title: session.title.clone(),
                    cwd: session.cwd.clone(),
                },
            );
        } else {
            pins.shift_remove(id);
        }
        self.access.write("pins.json", &pins)?;
        store.pins = pins;
        store.pins_changed = store.notify();
        Ok(json!({"pins":store.shortcuts(&self.config)}))
    }
}

fn preview(answer: &str, question: &str) -> Value {
    let text = if answer.is_empty() { question } else { answer };
    json!({"text":text.chars().take(400).collect::<String>()})
}
