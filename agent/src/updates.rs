use crate::{Host, feed::PAGE};
use anyhow::Result;
use futures_util::Stream;
use serde_json::{Value, json};
use std::{sync::Arc, time::Duration};
use tokio::time::timeout;

impl Host {
    pub fn updates(self: Arc<Self>) -> impl Stream<Item = Result<String>> + Send + 'static {
        let mut changes = self.store.lock().subscribe();
        async_stream::try_stream! {
            let host = self.clone();
            tokio::spawn(async move { host.refresh_all_pins().await; });
            self.recent().await;
            let mut since = 0;
            loop {
                changes.borrow_and_update();
                let (message, active) = {
                    let store = self.store.lock();
                    let rows = store.feed.recent().enumerate()
                        .filter(|(index, row)| *index < PAGE || row.active() || store.threads[&row.key].watching())
                        .map(|(_, row)| row).collect::<Vec<_>>();
                    let active = store.threads.values().any(|t| t.watching());
                    let mut data = json!({
                        "active":active, "problem": store.feed.failure,
                        "recent": rows.iter().map(|row| &row.id).collect::<Vec<_>>()
                    });
                    data["items"] = Value::Array(rows.into_iter()
                        .filter(|row| since == 0 || row.revision > since)
                        .map(|row| store.view(row, since, &self.config))
                        .collect());
                    if since == 0 {
                        data["computer"] = json!(self.computer);
                        data["destinations"] = self.config.destinations();
                    }
                    if since < store.pins_changed {
                        data["pins"] = Value::Array(store.shortcuts(&self.config));
                    }
                    since = store.version;
                    drop(store);
                    (data.to_string() + "\n", active)
                };
                yield message;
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
