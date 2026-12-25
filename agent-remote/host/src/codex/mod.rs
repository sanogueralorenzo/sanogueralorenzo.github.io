pub mod goals;
mod history;
pub mod messages;
mod rpc;
pub use rpc::Rejected;

use crate::{Host, now, turn::Approval};
use history::{Failure, Item, message};
use notify::{RecommendedWatcher, RecursiveMode, Watcher};
use serde::Deserialize;
use serde_json::Value;
use std::{
    path::PathBuf,
    sync::{Arc, Weak},
};
use tokio::sync::{Mutex, oneshot, watch};
use uuid::Uuid;

#[derive(Deserialize)]
struct EventTurn {
    id: String,
    status: Option<String>,
    error: Option<Failure>,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct Event {
    thread_id: String,
    goal: Option<goals::Goal>,
    turn: Option<EventTurn>,
    turn_id: Option<String>,
    item: Option<Item>,
    item_id: Option<String>,
    delta: Option<String>,
    command: Option<String>,
    reason: Option<String>,
}

pub struct Codex {
    name: String,
    home: PathBuf,
    socket: Option<PathBuf>,
    host: Weak<Host>,
    channel: Mutex<Option<rpc::Channel>>,
    pub reconnecting: Mutex<()>,
}

impl Codex {
    pub fn new(name: String, home: PathBuf, socket: Option<PathBuf>, host: Weak<Host>) -> Self {
        Self {
            name,
            home,
            socket,
            host,
            channel: Mutex::new(None),
            reconnecting: Mutex::new(()),
        }
    }
    fn event(
        self: &Arc<Self>,
        host: &Arc<Host>,
        method: &str,
        p: Event,
        id: Value,
        tx: rpc::Channel,
    ) {
        let key = format!("{}:{}", self.name, p.thread_id);
        match method {
            "thread/goal/updated" | "thread/goal/cleared" => {
                return host.update_goal(&key, p.goal);
            }
            "thread/queue/changed" => return host.refresh_queue(&key),
            _ => {}
        }
        let mut store = host.store.lock();
        let Some(thread) = store.threads.get_mut(&key) else {
            return;
        };
        let turn_id = p.turn.as_ref().map_or("", |t| t.id.as_str());
        if !thread.owned() {
            match method {
                "turn/started" => {
                    let previous = thread.begin(turn_id, "");
                    thread.turn.as_mut().unwrap().interruptible = true;
                    store.changed(&key, true);
                    drop(store);
                    if previous.is_some_and(|t| t.queue.is_some()) {
                        host.refresh_queue(&key);
                    }
                }
                "turn/completed" => {
                    thread.turn = None;
                    thread.session.busy = false;
                    thread.session.waiting = false;
                    thread.session.updated = now();
                    store.changed(&key, true);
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
        let mut home = false;
        if !id.is_null() {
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
            home = true;
        } else {
            match (method, p.item) {
                ("turn/started", _) => {}
                ("item/started", Some(Item::UserMessage { content }))
                    if run.question.is_empty() =>
                {
                    run.question = message(&content)
                }
                ("item/agentMessage/delta", _) => run.write(
                    p.item_id.as_deref().unwrap_or_default(),
                    p.delta.as_deref().unwrap_or_default(),
                    false,
                ),
                ("item/completed", Some(Item::AgentMessage { id, text })) => {
                    run.write(&id, &text, true)
                }
                ("turn/completed", _) if run.id == turn_id => {
                    let Some(turn) = p.turn else { return };
                    thread.finish(
                        turn.error.as_ref().map_or("", |e| &e.message),
                        turn.status.as_deref() == Some("interrupted"),
                    );
                    home = true;
                }
                _ => return,
            }
        }
        store.changed(&key, home);
    }

    pub fn watch(&self, id: &str, changed: watch::Sender<()>) -> Option<RecommendedWatcher> {
        let suffix = format!("{id}.jsonl");
        let mut watcher =
            notify::recommended_watcher(move |event: notify::Result<notify::Event>| {
                if let Ok(event) = event
                    && !event.kind.is_access()
                    && event
                        .paths
                        .iter()
                        .any(|p| p.to_string_lossy().ends_with(&suffix))
                {
                    changed.send_replace(());
                }
            })
            .ok()?;
        watcher
            .watch(&self.home.join("sessions"), RecursiveMode::Recursive)
            .ok()?;
        Some(watcher)
    }
}
