use super::{PAGE, Row};
use crate::{Host, claude, turn::Turn};
use anyhow::{Context, Result, ensure};
use futures_util::future::join_all;
use serde_json::{Value, json};

impl Host {
    async fn read_exchange(&self, row: &Row) -> Result<Turn> {
        let (provider, id) = row.key.split_once(':').context("Missing provider.")?;
        if let Some(api) = self.codex.get(provider) {
            api.exchange(id, &row.turn).await
        } else {
            let config = self
                .config
                .providers
                .get(provider)
                .context("Provider unavailable.")?;
            claude::exchange(&config.home, id, &row.turn).await
        }
    }

    async fn load(&self, mut row: Row) -> Row {
        if row.pending {
            match self.read_exchange(&row).await {
                Ok(turn) => {
                    row.prompt(&turn.question);
                    row.steers = turn.steers;
                    row.answer = turn.answer;
                    row.images = turn.images;
                    row.pending = false;
                    row.error.clear();
                }
                Err(_) => {
                    row.error =
                        "Couldn’t load this exchange from the CLI. Check the host and reconnect."
                            .into()
                }
            }
        }
        row
    }

    pub async fn message(&self, id: &str) -> Result<Row> {
        let row = self.store.lock().message(id)?;
        let row = self.load(row).await;
        ensure!(!row.pending, "Original message unavailable.");
        Ok(row)
    }

    pub async fn recent(&self) {
        let pending = self
            .store
            .lock()
            .feed
            .rows
            .values()
            .rev()
            .take(PAGE)
            .filter(|r| r.pending)
            .cloned()
            .collect::<Vec<_>>();
        let loaded = join_all(pending.into_iter().map(|r| self.load(r))).await;
        let mut store = self.store.lock();
        for row in loaded {
            if let Some(old) = store.feed.rows.get_mut(&row.id)
                && old.pending
                && old.revision == row.revision
            {
                *old = row;
            }
        }
    }

    pub async fn history(&self, before: &str) -> Result<Value> {
        let (page, more) = self.store.lock().page(before)?;
        let loaded = join_all(page.into_iter().map(|r| self.load(r))).await;
        let store = self.store.lock();
        let items = loaded
            .iter()
            .map(|row| {
                let live = store.feed.rows.get(&row.id).filter(|r| !r.pending);
                store.view(live.unwrap_or(row), 0)
            })
            .collect::<Vec<_>>();
        Ok(json!({"items":items,"more":more}))
    }
}
