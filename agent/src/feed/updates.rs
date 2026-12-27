use super::{PAGE, viewing::View};
use crate::{Host, sessions::Store};
use anyhow::Result;
use futures_util::Stream;
use serde::Serialize;
use serde_json::{Value, json};
use std::{sync::Arc, time::Duration};
use tokio::time::interval;

#[derive(PartialEq, Serialize)]
struct Recent {
    id: String,
    session: String,
    created: u64,
    state: String,
    unread: Option<String>,
}

#[derive(Default)]
struct Cursor {
    since: u64,
    recent: Vec<Recent>,
    active: bool,
    problem: Option<String>,
}

impl Store {
    fn recent_chats(&self) -> Vec<Recent> {
        self.feed
            .recent()
            .enumerate()
            .filter_map(|(index, row)| {
                let thread = &self.threads[&row.key];
                let unread = &thread.session.unread;
                (index < PAGE || row.active() || thread.watching() || unread.is_some()).then(|| {
                    Recent {
                        id: row.id.clone(),
                        session: row.key.clone(),
                        created: row.created,
                        state: row.state.clone(),
                        unread: unread.clone(),
                    }
                })
            })
            .collect()
    }
}

impl Cursor {
    fn update(&mut self, store: &Store, view: &View, host: &Host) -> Option<Value> {
        let since = self.since;
        let mut data = serde_json::Map::new();
        let previous_active = self.active;
        if since == 0 || store.feed.summary_revision > since {
            let recent = store.recent_chats();
            if since == 0 || self.recent != recent {
                data.insert("recent".into(), json!(recent));
                self.recent = recent;
            }
            self.active = store.threads.values().any(|t| t.watching());
        }
        let problem = match view {
            View::Unavailable => Some("Could not open this chat. Select it again to retry.".into()),
            _ => store.feed.failure.clone(),
        };
        if since == 0 {
            data.insert("computer".into(), json!(host.computer));
            data.insert("destinations".into(), host.config.destinations());
        }
        if since < store.pins_changed {
            data.insert("pins".into(), Value::Array(store.shortcuts(&host.config)));
        }
        if let View::Open(open) = view
            && let Some(id) = store.feed.latest.get(&open.key)
        {
            let row = &store.feed.rows[id];
            let thread = &store.threads[&open.key];
            let message = since == 0 || row.revision > since;
            if message {
                data.insert("current".into(), store.view(row, since, &host.config));
            } else if thread.progress_revision > since
                && let Some(turn) = thread.turn.as_ref().filter(|turn| turn.busy)
            {
                data.insert(
                    "progress".into(),
                    json!({
                        "text": turn.progress.last(), "count": turn.progress_count(),
                    }),
                );
            }
            if message || thread.activity_revision > since {
                data.insert(
                    "activity".into(),
                    json!({
                        "goal":thread.goal.as_ref().filter(|g| g.status != "complete"),
                        "queue":thread.turn.as_ref().and_then(|t| t.queue.as_ref()),
                    }),
                );
            }
        }
        let changed = self.active != previous_active || self.problem != problem || !data.is_empty();
        self.since = store.version;
        self.problem = problem;
        changed.then(|| {
            data.insert("active".into(), json!(self.active));
            data.insert("problem".into(), json!(self.problem));
            Value::Object(data)
        })
    }
}

impl Host {
    pub fn updates(
        self: Arc<Self>,
        session: Option<String>,
    ) -> impl Stream<Item = Result<String>> + Send + 'static {
        let mut changes = self.store.lock().subscribe();
        async_stream::try_stream! {
            let host = self.clone();
            tokio::spawn(async move { host.refresh_all_pins().await; });
            self.recent().await;
            let mut view = View::select(&self, session.as_deref()).await;
            let mut cursor = Cursor::default();
            let mut heartbeat = interval(Duration::from_secs(45));
            loop {
                changes.borrow_and_update();
                if matches!(view, View::Latest) {
                    let key = self.store.lock().feed.recent().next().map(|row| row.key.clone());
                    view = View::select(&self, key.as_deref()).await;
                }
                let update = cursor.update(&self.store.lock(), &view, &self);
                if let Some(data) = update {
                    yield data.to_string() + "\n";
                    heartbeat.reset();
                }
                tokio::select! {
                    result = changes.changed() => if result.is_err() { return; },
                    _ = heartbeat.tick(), if cursor.active => yield "\n".into(),
                }
            }
        }
    }
}
