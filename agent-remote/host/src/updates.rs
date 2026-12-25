use crate::{
    Host,
    codex::{goals::Goal, messages::Queued},
    server::{Action, Input},
    sessions::Info,
    turn::{Session, Thread, TurnView},
};
use anyhow::Result;
use futures_util::Stream;
use serde::Serialize;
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
    queue: Option<Vec<Queued>>,
    goal: Option<Goal>,
    recovery_id: Option<String>,
}

#[derive(Serialize)]
struct Update<'a> {
    #[serde(flatten)]
    info: Info<'a>,
    session: &'a Session,
    #[serde(skip_serializing_if = "Option::is_none")]
    recovery: Option<&'a crate::queue::Recovery>,
    watching: bool,
    #[serde(skip_serializing_if = "std::ops::Not::not")]
    append: bool,
    #[serde(skip_serializing_if = "Option::is_none")]
    turn: Option<TurnView<'a>>,
    #[serde(skip_serializing_if = "Option::is_none")]
    goal: Option<&'a Option<Goal>>,
}

impl Previous {
    fn render<'a>(&mut self, thread: &'a Thread, info: Info<'a>) -> Update<'a> {
        let mut reply = Update {
            info,
            session: &thread.session,
            recovery: thread.recovery.as_ref(),
            watching: thread.watching(),
            append: false,
            turn: None,
            goal: Some(&thread.goal),
        };
        if let Some(run) = &thread.turn {
            if self.id == run.id
                && self.queue == run.queue
                && self.goal == thread.goal
                && self.recovery_id.as_ref() == thread.recovery.as_ref().map(|r| &r.id)
                && let Some(delta) = run.answer.strip_prefix(&self.answer)
            {
                reply.append = true;
                reply.goal = None;
                reply.recovery = None;
                reply.turn = Some(run.view(Some(delta)));
                self.answer.push_str(delta);
                return reply;
            }
            reply.turn = Some(run.view(None));
            self.id.clone_from(&run.id);
            self.answer.clone_from(&run.answer);
            self.queue.clone_from(&run.queue);
        } else {
            *self = Self::default();
        }
        self.goal.clone_from(&thread.goal);
        self.recovery_id = thread.recovery.as_ref().map(|r| r.id.clone());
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
        store.threads.get(key).is_none_or(|t| {
            t.version != version && (!alert || t.needs_sync() || attention(t).is_some())
        })
    }

    pub async fn updates(
        self: Arc<Self>,
        input: Input,
    ) -> Result<impl Stream<Item = Result<String>> + Send + 'static> {
        let alert = input.action == Action::Attention;
        let key = input.key;
        let mut version = input.home_version;
        if key.is_empty() {
            anyhow::ensure!(!alert, "Missing thread.");
            self.scan_all().await?;
        } else {
            self.prepare(&key, input.force, alert).await?;
        }
        let mut changes = self.store.lock().subscribe();
        Ok(async_stream::try_stream! {
            let mut previous = Previous::default();
            let (files, mut file_events) = watch::channel(());
            let mut watcher = None;
            loop {
                changes.borrow_and_update();
                let reply = if key.is_empty() {
                    let (line,current,watching) = self.home(version).await?;
                    version = current;
                    Some((Ok(line),watching))
                } else {
                    let store = self.store.lock();
                    let Some(thread) = store.threads.get(&key) else { break };
                    if thread.needs_sync(){break;}
                    version = thread.version;
                    if thread.session.busy && !thread.owned() && watcher.is_none()
                        && let Some((name, id)) = key.split_once(':')
                        && let Some(api) = self.codex.get(name)
                    {
                        watcher = api.watch(id, files.clone());
                    }
                    if alert {
                        attention(thread).map(|a| (serde_json::to_string(&a), false))
                    } else {
                        let reply = previous.render(thread, self.info(&store));
                        Some((serde_json::to_string(&reply), reply.watching))
                    }
                };
                if let Some((line, watching)) = reply {
                    let mut line = line?;
                    line.push('\n');
                    yield line;
                    if !watching { break }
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
