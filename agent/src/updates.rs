use crate::{Host, feed::PAGE};
use anyhow::Result;
use futures_util::Stream;
use serde_json::json;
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
                    let rows = &store.feed.rows;
                    let start = rows.len().saturating_sub(PAGE);
                    let items = rows.values().enumerate()
                        .filter(|(index, row)| {
                            if since == 0 {
                                *index >= start || row.active()
                            } else {
                                row.revision > since
                            }
                        })
                        .map(|(_, row)| store.view(row, since, &self.config))
                        .collect::<Vec<_>>();
                    let active = store.threads.values().any(|t| t.watching());
                    let mut data = json!({
                        "active":active,
                        "items": items, "problem": store.feed.failure,
                        "before": rows.get_index(start).map(|(id, _)| id), "more": start > 0
                    });
                    if since == 0 {
                        data["reset"] = true.into();
                        data["computer"] = json!(self.computer);
                    }
                    if since < store.pins_changed {
                        data["pins"] = json!(store.shortcuts(&self.config));
                    }
                    since = store.version;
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
