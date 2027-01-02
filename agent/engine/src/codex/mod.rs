mod account;
mod generation;
pub mod goals;
mod history;
pub mod messages;
mod models;
pub use models::{Model, Models};
mod pins;
mod read;
pub mod realtime;
mod rpc;
mod thread;
pub use thread::{CodexThread, ThreadCreated, ThreadListener};
mod transcript;
pub use rpc::Rejected;

use crate::{
    Engine, now,
    turn::{Approval, ModelSettings},
};
use history::{Failure, Item};

use serde::Deserialize;

use std::{
    path::PathBuf,
    sync::{Arc, Weak},
};
use tokio::sync::{Mutex, oneshot};
use uuid::Uuid;

#[derive(Deserialize)]
struct EventTurn {
    id: String,
    #[serde(rename = "durationMs")]
    duration_ms: Option<u64>,
    status: Option<String>,
    error: Option<Failure>,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct Event {
    thread_id: String,
    thread_name: Option<String>,
    thread_settings: Option<ModelSettings>,
    read_state: Option<read::ReadState>,
    goal: Option<goals::Goal>,
    turn: Option<EventTurn>,
    turn_id: Option<String>,
    item: Option<Item>,
    command: Option<String>,
    reason: Option<String>,
}

pub struct Codex {
    name: String,
    home: PathBuf,
    socket: Option<PathBuf>,
    host: Weak<Engine>,
    pub(crate) voice: realtime::Signals,
    generations: generation::Generations,
    on_thread_created: Option<ThreadListener>,
    channel: Mutex<Option<rpc::Channel>>,
    pub reconnecting: Mutex<()>,
}

impl Codex {
    pub fn new(
        name: String,
        home: PathBuf,
        socket: Option<PathBuf>,
        host: Weak<Engine>,
        on_thread_created: Option<ThreadListener>,
    ) -> Self {
        Self {
            name,
            home,
            socket,
            host,
            voice: Default::default(),
            generations: Default::default(),
            on_thread_created,
            channel: Mutex::new(None),
            reconnecting: Mutex::new(()),
        }
    }
    fn event(
        self: &Arc<Self>,
        host: &Arc<Engine>,
        method: &str,
        p: Event,
        id: Option<rpc::Id>,
        tx: rpc::Channel,
    ) {
        let key = format!("{}:{}", self.name, p.thread_id);
        match method {
            "thread/goal/updated" | "thread/goal/cleared" => {
                return host.update_goal(&key, p.goal);
            }
            "thread/section/changed" | "thread/archived" | "thread/unarchived" => {
                if !host.store.lock().has_clients() {
                    return;
                }
                let host = host.clone();
                let provider = self.name.clone();
                tokio::spawn(async move {
                    host.refresh_pins(&provider).await;
                });
                return;
            }
            "thread/readState/changed" => {
                if let Some(state) = p.read_state {
                    host.store.lock().set_unread(&key, state.unread());
                }
                return;
            }
            "thread/queue/changed" => return host.refresh_queue(&key),
            "thread/settings/updated" => {
                if let Some(settings) = p.thread_settings {
                    host.store.lock().set_model(&key, &settings);
                }
                return;
            }
            _ => {}
        }
        let mut store = host.store.lock();
        if method == "thread/name/updated"
            && let Some(name) = p.thread_name
        {
            store.renamed(&key, &name);
            return;
        }
        let Some(thread) = store.threads.get_mut(&key) else {
            return;
        };
        let turn_id = p.turn.as_ref().map_or("", |t| t.id.as_str());
        if !thread.owned() {
            match method {
                "turn/started" => {
                    let previous = thread.begin(turn_id, "");
                    thread.turn.as_mut().unwrap().interruptible = true;
                    store.changed(&key);
                    drop(store);
                    if previous.is_some_and(|t| t.queued || t.queue.is_some()) {
                        host.refresh_queue(&key);
                    }
                }
                "turn/completed" => {
                    thread.turn = None;
                    thread.session.busy = false;
                    thread.session.waiting = false;
                    thread.session.updated = now();
                    store.changed(&key);
                }
                _ => {}
            }
            return;
        }
        let run = thread.turn.as_mut().unwrap();
        if method == "turn/started" {
            run.id = turn_id.into();
            run.interruptible = true;
        }
        if p.turn_id.as_deref().is_some_and(|t| t != run.id) {
            return;
        }
        if let Some(id) = id {
            if !matches!(
                method,
                "item/commandExecution/requestApproval" | "item/fileChange/requestApproval"
            ) {
                return rpc::respond(tx, id, None);
            }
            let text = p
                .command
                .filter(|s| !s.is_empty())
                .or_else(|| p.reason.filter(|s| !s.is_empty()))
                .unwrap_or_else(|| format!("Allow file changes in {}?", thread.session.cwd));
            let (reply, rx) = oneshot::channel();
            run.approvals.push_back(Approval {
                id: Uuid::new_v4().to_string(),
                text,
                reply,
            });
            rpc::respond(tx, id, Some(rx));
            thread.session.waiting = true;
        } else {
            match (method, p.item) {
                ("turn/started", _) => {}
                ("item/started", Some(item @ Item::UserMessage { .. })) => {
                    if let Item::UserMessage {
                        client_id: Some(client),
                        ..
                    } = &item
                        && let Some(paths) = thread.queued_uploads.remove(client)
                    {
                        run.uploads.extend(paths);
                    }
                    run.append(item);
                }
                (
                    "item/completed",
                    Some(item @ (Item::ImageGeneration { .. } | Item::AgentMessage { .. })),
                ) => {
                    let count = run.progress.len();
                    run.append(item);
                    if run.progress.len() != count {
                        store.progress_changed(&key);
                    }
                    return;
                }
                ("turn/completed", _) if run.id == turn_id => {
                    let Some(turn) = p.turn else { return };
                    run.duration_ms = turn.duration_ms;
                    thread.finish(
                        turn.error.as_ref().map_or("", |e| &e.message),
                        turn.status.as_deref() == Some("interrupted"),
                    );
                }
                _ => return,
            }
        }
        store.changed(&key);
    }
}
