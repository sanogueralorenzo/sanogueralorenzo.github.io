use crate::Host;
use anyhow::Result;
use futures_util::Stream;
use serde_json::json;
use std::{sync::Arc, time::Duration};
use tokio::time::{sleep, timeout};

impl Host {
    pub fn updates(self: Arc<Self>) -> impl Stream<Item = Result<String>> + Send + 'static {
        let mut changes = self.store.lock().subscribe();
        async_stream::try_stream! {
            let mut since = 0;
            loop {
                changes.borrow_and_update();
                let message = {
                    let store = self.store.lock();
                    let rows = &store.feed.rows;
                    let mut start = rows.len().saturating_sub(40);
                    if since == 0 && let Some(active) = rows.values().position(|row|row.active()) {
                        start = start.min(active);
                    }
                    let items = rows.values().enumerate()
                        .filter(|(index, row)| {
                            if since == 0 {
                                *index >= start
                            } else {
                                row.revision > since
                            }
                        })
                        .map(|(_, row)| store.view(row))
                        .collect::<Vec<_>>();
                    let mut data = json!({"items":items,"problem":store.feed.failure});
                    if since == 0 {
                        data["reset"] = true.into();
                        data["more"] = (start > 0).into();
                        data["computer"] = json!(self.computer);
                    }
                    since = store.version;
                    data.to_string() + "\n"
                };
                yield message;
                loop {
                    match timeout(Duration::from_secs(20), changes.changed()).await {
                        Err(_) => yield "\n".into(),
                        Ok(Ok(())) => break,
                        Ok(Err(_)) => return,
                    }
                }
                sleep(Duration::from_millis(80)).await;
            }
        }
    }
}
