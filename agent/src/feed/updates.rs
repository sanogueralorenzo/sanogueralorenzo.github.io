use super::PAGE;
use crate::{Host, sessions::Store};
use anyhow::Result;
use futures_util::Stream;
use serde_json::{Value, json};
use std::{sync::Arc, time::Duration};
use tokio::time::timeout;

impl Store {
    fn summary(&self) -> (Value, bool) {
        let mut recent = Vec::new();
        for (index, row) in self.feed.recent().enumerate() {
            let thread = &self.threads[&row.key];
            if index >= PAGE
                && !row.active()
                && !thread.watching()
                && thread.session.unread.is_none()
            {
                continue;
            }
            recent.push(json!({
                "id":row.id, "session":row.key, "created":row.created, "state":row.state,
                "unread":thread.session.unread
            }));
        }
        let active = self.threads.values().any(|t| t.watching());
        let mut data = json!({"active":active, "problem":self.feed.failure});
        data["recent"] = Value::Array(recent);
        (data, active)
    }
}

impl Host {
    pub fn updates(
        self: Arc<Self>,
        mut session: Option<String>,
    ) -> impl Stream<Item = Result<String>> + Send + 'static {
        let mut changes = self.store.lock().subscribe();
        async_stream::try_stream! {
            let host = self.clone();
            tokio::spawn(async move { host.refresh_all_pins().await; });
            self.recent().await;
            let mut view = None;
            let mut since = 0;
            let mut previous = Value::Null;
            let mut unavailable = false;
            loop {
                if view.is_none() && !unavailable {
                    if session.is_none() {
                        session = self.store.lock().feed.recent().next().map(|row| row.key.clone());
                    }
                    if let Some(key) = session.as_deref().filter(|key| !key.is_empty()) {
                        match self.view_chat(key).await {
                            Ok(open) => view = Some(open),
                            Err(_) => unavailable = true,
                        }
                    }
                }
                let (data, active) = {
                    let store = self.store.lock();
                    changes.borrow_and_update();
                    let (mut data, active) = store.summary();
                    if unavailable {
                        data["problem"] = json!("Could not open this chat. Select it again to retry.");
                    }
                    let changed = previous != data;
                    if changed {
                        previous.clone_from(&data);
                    } else {
                        data.as_object_mut().unwrap().remove("recent");
                    }
                    if since == 0 {
                        data["computer"] = json!(self.computer);
                        data["destinations"] = self.config.destinations();
                    }
                    let pins = since < store.pins_changed;
                    if pins {
                        data["pins"] = Value::Array(store.shortcuts(&self.config));
                    }
                    let selected = view.as_ref()
                        .and_then(|open| store.feed.latest.get(&open.key))
                        .map(|id| &store.feed.rows[id])
                        .filter(|row| since == 0 || row.revision > since);
                    if let Some(row) = selected {
                        data["current"] = store.view(row, since, &self.config);
                    }
                    since = store.version;
                    ((changed || pins || selected.is_some()).then_some(data), active)
                };
                if let Some(data) = data {
                    yield data.to_string() + "\n";
                } else if active {
                    yield "\n".into();
                }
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
