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
            self.recent().await;
            let mut since = 0;
            loop {
                changes.borrow_and_update();
                let message = {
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
                        .map(|(_, row)| store.view(row, since))
                        .collect::<Vec<_>>();
                    let mut data = json!({
                        "items": items, "problem": store.feed.failure,
                        "before": rows.get_index(start).map(|(id, _)| id), "more": start > 0
                    });
                    if since == 0 {
                        data["reset"] = true.into();
                        data["computer"] = json!(self.computer);
                    }
                    since = store.version;
                    data.to_string() + "\n"
                };
                yield message;
                loop {
                    match timeout(Duration::from_secs(8), changes.changed()).await {
                        Err(_) => { yield "\n".into(); self.recent().await; },
                        Ok(Ok(())) => break,
                        Ok(Err(_)) => return,
                    }
                }
            }
        }
    }
}
