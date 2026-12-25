pub mod goals;
pub mod messages;
mod rpc;

use crate::{
    Host, now,
    turn::{Approval, Session, Turn},
};
use anyhow::{Context, Result, ensure};
use messages::message;
use notify::{RecommendedWatcher, RecursiveMode, Watcher};
use serde_json::{Value, json};
use std::{
    collections::HashSet,
    path::PathBuf,
    sync::{Arc, Weak},
};
use tokio::sync::{Mutex, oneshot, watch};
use uuid::Uuid;

pub struct Codex {
    name: String,
    home: PathBuf,
    socket: Option<PathBuf>,
    host: Weak<Host>,
    channel: Mutex<Option<rpc::Channel>>,
}

impl Codex {
    pub fn new(name: String, home: PathBuf, socket: Option<PathBuf>, host: Weak<Host>) -> Self {
        Self {
            name,
            home,
            socket,
            host,
            channel: Mutex::new(None),
        }
    }
    fn event(
        self: &Arc<Self>,
        host: &Arc<Host>,
        method: &str,
        p: &Value,
        id: &Value,
        tx: rpc::Channel,
    ) {
        let Some(thread_id) = p["threadId"].as_str() else {
            return;
        };
        let key = format!("{}:{thread_id}", self.name);
        match method {
            "thread/goal/updated" | "thread/goal/cleared" => {
                return host.update_goal(&key, p["goal"].clone());
            }
            "thread/queue/changed" => return host.refresh_queue(&key),
            _ => {}
        }
        let mut store = host.store.lock();
        let Some(thread) = store.threads.get_mut(&key) else {
            return;
        };
        let turn_id = p["turn"]["id"].as_str().unwrap_or_default();
        let item = &p["item"];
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
        if p["turnId"].as_str().is_some_and(|t| t != run.id) {
            return;
        }
        let mut home = false;
        if !id.is_null() {
            if !matches!(
                method,
                "item/commandExecution/requestApproval" | "item/fileChange/requestApproval"
            ) {
                return rpc::respond(tx, id.clone(), None);
            }
            let text = ["command", "reason"]
                .into_iter()
                .find_map(|k| p[k].as_str().filter(|v| !v.is_empty()))
                .map(str::to_owned)
                .unwrap_or_else(|| format!("Allow file changes in {}?", thread.session.cwd));
            let (reply, rx) = oneshot::channel();
            run.approvals.push_back(Approval {
                id: Uuid::new_v4().to_string(),
                text,
                reply,
            });
            rpc::respond(tx, id.clone(), Some(rx));
            thread.session.waiting = true;
            home = true;
        } else {
            match method {
                "turn/started" => {}
                "item/started" if item["type"] == "userMessage" && run.question.is_empty() => {
                    run.question = message(&item["content"])
                }
                "item/agentMessage/delta" => run.write(
                    p["itemId"].as_str().unwrap_or_default(),
                    p["delta"].as_str().unwrap_or_default(),
                    false,
                ),
                "item/completed" if item["type"] == "agentMessage" => run.write(
                    item["id"].as_str().unwrap_or_default(),
                    item["text"].as_str().unwrap_or_default(),
                    true,
                ),
                "turn/completed" if run.id == turn_id => {
                    thread.finish(
                        p["turn"]["error"]["message"].as_str().unwrap_or_default(),
                        p["turn"]["status"] == "interrupted",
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

    pub async fn list(self: &Arc<Self>, find: Option<&str>) -> Result<Vec<Session>> {
        let mut params = json!({"sortKey":"updated_at","currentAccountOnly":true,"sourceKinds":["cli","vscode","appServer","exec"]});
        if let Some(id) = find {
            params["limit"] = json!(1);
            params["includedThreadIds"] = json!([id]);
        } else {
            params["limit"] = json!(100);
            params["useStateDbOnly"] = json!(true);
        }
        let state: Value = tokio::fs::read(self.home.join(".codex-global-state.json"))
            .await
            .ok()
            .and_then(|s| serde_json::from_slice(&s).ok())
            .unwrap_or_default();
        let pins: HashSet<_> = state["pinned-thread-ids"]
            .as_array()
            .into_iter()
            .flatten()
            .filter_map(Value::as_str)
            .collect();
        let mut sessions = vec![];
        loop {
            let page = self.request("thread/list", params.clone()).await?;
            for t in page["data"].as_array().context("Missing thread list")? {
                let preview = t["preview"].as_str().unwrap_or_default();
                if t["ephemeral"] == true || preview.starts_with("<realtime_delegation>") {
                    continue;
                }
                let id = t["id"].as_str().context("Missing thread id")?;
                let busy = t["status"]["type"] == "active";
                let waiting = busy
                    && t["status"]["activeFlags"]
                        .as_array()
                        .into_iter()
                        .flatten()
                        .any(|v| v == "waitingOnApproval" || v == "waitingOnUserInput");
                let title = t["name"]
                    .as_str()
                    .filter(|s| !s.is_empty())
                    .or_else(|| (!preview.is_empty()).then_some(preview))
                    .unwrap_or("Untitled thread");
                sessions.push(Session {
                    key: format!("{}:{id}", self.name),
                    title: title.into(),
                    busy,
                    waiting,
                    pinned: pins.contains(id),
                    cwd: t["cwd"].as_str().unwrap_or_default().into(),
                    updated: t["updatedAt"].as_u64().unwrap_or_default() * 1000,
                });
            }
            if find.is_some() || page["nextCursor"].as_str().is_none_or(str::is_empty) {
                return Ok(sessions);
            }
            params["cursor"] = page["nextCursor"].clone();
        }
    }
    pub async fn read(self: &Arc<Self>, id: &str) -> Result<Option<Turn>> {
        let history = self
            .request(
                "thread/turns/list",
                json!({"threadId":id,"limit":1,"itemsView":"full","sortDirection":"desc"}),
            )
            .await?;
        let t = &history["data"][0];
        if t.is_null() {
            return Ok(None);
        }
        let items = t["items"].as_array().context("Missing turn items")?;
        let mut prompts = items
            .iter()
            .filter(|i| i["type"] == "userMessage")
            .map(|i| message(&i["content"]));
        let answer = items
            .iter()
            .rev()
            .find(|i| i["type"] == "agentMessage")
            .and_then(|i| i["text"].as_str())
            .unwrap_or_default();
        Ok(Some(Turn {
            id: t["id"].as_str().context("Missing turn id")?.into(),
            question: prompts.next().unwrap_or_default(),
            steers: prompts.collect(),
            answer: answer.into(),
            busy: t["status"] == "inProgress",
            stopped: t["status"] == "interrupted",
            error: t["error"]["message"].as_str().unwrap_or_default().into(),
            interruptible: true,
            ..Default::default()
        }))
    }
    pub async fn resume(self: &Arc<Self>, id: &str) -> Result<()> {
        match self
            .request("thread/resume", json!({"threadId":id,"excludeTurns":true}))
            .await
        {
            Ok(r) => ensure!(
                r["thread"]["status"]["type"] != "active",
                "This session is working in another window."
            ),
            Err(e)
                if e.downcast_ref::<rpc::Rejected>().is_some_and(|r| {
                    r.0 == -32600 && r.1.contains("already has an active writer")
                }) =>
            {
                anyhow::bail!(
                    "Another Codex client owns this thread. Go back to send a separate request."
                )
            }
            Err(e) => return Err(e),
        }
        Ok(())
    }
}
