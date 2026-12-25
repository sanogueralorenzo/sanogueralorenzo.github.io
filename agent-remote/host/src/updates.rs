use crate::{Host, turn::Thread};
use anyhow::Result;
use futures_util::Stream;
use serde_json::{Value, json};
use std::{sync::Arc, time::Duration};
use tokio::{
    sync::watch,
    time::{Instant, sleep, sleep_until},
};

const HEARTBEAT: Duration = Duration::from_secs(45);
const BATCH: Duration = Duration::from_millis(120);

#[derive(Default)]
struct Previous {
    id: String,
    answer: String,
    queue: Option<Vec<Value>>,
    goal: Value,
}

impl Previous {
    fn render(&mut self, thread: &Thread, mut reply: Value) -> Value {
        reply["session"] = json!(thread.session);
        reply["watching"] = json!(thread.watching());
        if let Some(run) = &thread.turn {
            if self.id == run.id
                && self.queue == run.queue
                && self.goal == thread.goal
                && let Some(delta) = run.answer.strip_prefix(&self.answer)
            {
                reply["append"] = json!(true);
                reply["turn"] = run.view(Some(delta));
                self.answer.push_str(delta);
                return reply;
            }
            reply["turn"] = run.view(None);
            self.id.clone_from(&run.id);
            self.answer.clone_from(&run.answer);
            self.queue.clone_from(&run.queue);
        } else {
            *self = Self::default();
        }
        self.goal.clone_from(&thread.goal);
        reply["goal"] = thread.goal.clone();
        reply
    }
}

fn attention(thread: &Thread) -> Option<Value> {
    match &thread.turn {
        Some(run) if !run.approvals.is_empty() || (!thread.watching() && !run.stopped) => {
            Some(run.notification())
        }
        _ if !thread.watching() => Some(json!({})),
        _ => None,
    }
}

impl Host {
    fn changed(&self, key: &str, version: u64, alert: bool) -> bool {
        let store = self.store.lock();
        if key.is_empty() {
            return store.version != version;
        }
        store
            .threads
            .get(key)
            .is_none_or(|t| t.version != version && (!alert || attention(t).is_some()))
    }

    pub async fn updates(
        self: Arc<Self>,
        input: Value,
    ) -> Result<impl Stream<Item = Result<String>> + Send + 'static> {
        let alert = input["action"] == "attention";
        let key = input["key"].as_str().unwrap_or_default().to_owned();
        let mut version = input["homeVersion"].as_u64().unwrap_or(0);
        if key.is_empty() {
            anyhow::ensure!(!alert, "Missing thread.");
            self.scan_all().await;
        } else {
            let force = input["force"] == true;
            self.prepare(&key, force, alert).await?;
            self.read(&key, force).await?;
        }
        let mut changes = self.store.lock().subscribe();
        Ok(async_stream::try_stream! {
            let mut previous = Previous::default();
            let (files, mut file_events) = watch::channel(());
            let mut watcher = None;
            loop {
                changes.borrow_and_update();
                let reply = if key.is_empty() {
                    let home = self.home(version);
                    version = home["version"].as_u64().unwrap_or_default();
                    Some(home)
                } else {
                    let store = self.store.lock();
                    let Some(thread) = store.threads.get(&key) else { break };
                    version = thread.version;
                    if thread.session.busy && !thread.owned() && watcher.is_none()
                        && let Some((name, id)) = key.split_once(':')
                        && let Some(api) = self.codex.get(name)
                    {
                        watcher = api.watch(id, files.clone());
                    }
                    if alert { attention(thread) } else { Some(previous.render(thread, self.info(&store))) }
                };
                if let Some(reply) = reply {
                    yield format!("{reply}\n");
                    if reply["watching"] != true { break }
                }
                let mut heartbeat = Instant::now() + HEARTBEAT;
                loop {
                    tokio::select! {
                        _ = sleep_until(heartbeat) => {
                            yield "\n".to_owned();
                            heartbeat = Instant::now() + HEARTBEAT;
                        }
                        _ = file_events.changed() => break,
                        _ = changes.changed() => {
                            if self.changed(&key, version, alert) { break }
                        }
                    }
                }
                sleep(BATCH).await;
                file_events.borrow_and_update();
                if !key.is_empty() {
                    self.read(&key, false).await?;
                }
            }
        })
    }
}
