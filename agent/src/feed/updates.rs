use super::PAGE;
use crate::{Config, Host, sessions::Store};
use anyhow::Result;
use futures_util::Stream;
use serde_json::{Value, json};
use std::{sync::Arc, time::Duration};
use tokio::time::timeout;

impl Store {
    fn snapshot(&self, since: u64, config: &Config, computer: &str) -> (Value, bool) {
        let mut recent = Vec::new();
        let mut items = Vec::new();
        for (index, row) in self.feed.recent().enumerate() {
            if index >= PAGE && !row.active() && !self.threads[&row.key].watching() {
                continue;
            }
            recent.push(&row.id);
            if since == 0 || row.revision > since {
                items.push(self.view(row, since, config));
            }
        }
        let active = self.threads.values().any(|t| t.watching());
        let mut data = json!({
            "active": active,
            "problem": self.feed.failure,
            "recent": recent,
        });
        data["items"] = Value::Array(items);
        if since == 0 {
            data["computer"] = json!(computer);
            data["destinations"] = config.destinations();
        }
        if since < self.pins_changed {
            data["pins"] = Value::Array(self.shortcuts(config));
        }
        (data, active)
    }
}

impl Host {
    pub fn updates(self: Arc<Self>) -> impl Stream<Item = Result<String>> + Send + 'static {
        let mut changes = self.store.lock().subscribe();
        async_stream::try_stream! {
            let host = self.clone();
            tokio::spawn(async move { host.refresh_all_pins().await; });
            self.recent().await;
            let mut since = 0;
            loop {
                let (data, active) = {
                    let store = self.store.lock();
                    changes.borrow_and_update();
                    let snapshot = store.snapshot(since, &self.config, &self.computer);
                    since = store.version;
                    snapshot
                };
                yield data.to_string() + "\n";
                loop {
                    if !active {
                        if changes.changed().await.is_err() { return; }
                        break;
                    }
                    match timeout(Duration::from_secs(45), changes.changed()).await {
                        Err(_) => yield "\n".into(),
                        Ok(Ok(())) => break,
                        Ok(Err(_)) => return,
                    }
                }
            }
        }
    }
}
