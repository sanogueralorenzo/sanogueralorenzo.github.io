pub mod progress;
use crate::{
    Engine,
    codex::{goals::Goal, messages::Queued},
    now,
    queue::{Queue, Recovery},
};
use anyhow::{Context, Result, ensure};
use serde::{Deserialize, Serialize};
use serde_json::json;
use std::collections::VecDeque;
use tokio::sync::oneshot;

#[derive(Clone, Debug, Default, Serialize, Deserialize, PartialEq)]
pub struct ModelSettings {
    pub model: Option<String>,
    #[serde(alias = "reasoningEffort")]
    pub effort: Option<String>,
}

#[derive(Clone, Debug, Default, Serialize, Deserialize, PartialEq)]
pub struct Session {
    pub title: String,
    pub key: String,
    pub cwd: String,
    pub settings: ModelSettings,
    pub updated: u64,
    pub unread: Option<String>,
    pub busy: bool,
    pub waiting: bool,
}

#[derive(Clone)]
pub struct Image {
    pub item: String,
    pub index: usize,
    pub generated: bool,
}

pub struct Approval {
    pub id: String,
    pub text: String,
    pub(crate) reply: oneshot::Sender<bool>,
}

#[derive(Default)]
pub struct Turn {
    pub id: String,
    pub(crate) client_id: Option<String>,
    pub(crate) uploads: Vec<tempfile::TempPath>,
    pub(crate) created: u64,
    pub duration_ms: Option<u64>,
    pub(crate) saved_progress: usize,
    pub(crate) question: String,
    pub(crate) steers: Vec<String>,
    pub(crate) answer: String,
    pub progress: Vec<String>,
    pub(crate) images: Vec<Image>,
    pub busy: bool,
    pub stopped: bool,
    pub error: String,
    pub(crate) local: bool,
    pub queue: Option<Vec<Queued>>,
    pub(crate) queued: bool,
    pub approvals: VecDeque<Approval>,
    pub(crate) interrupt: Option<oneshot::Sender<()>>,
    pub(crate) interruptible: bool,
}

pub fn title(text: &str) -> String {
    text.split_whitespace()
        .take(16)
        .collect::<Vec<_>>()
        .join(" ")
        .chars()
        .take(96)
        .collect()
}

impl Turn {
    pub(crate) fn set_queue(&mut self, items: Vec<Queued>) {
        self.queued = !items.is_empty();
        self.queue = Some(items);
    }

    pub fn progress_count(&self) -> usize {
        self.saved_progress.max(self.progress.len())
    }

    pub fn can_stop(&self) -> bool {
        self.busy && (self.interruptible || self.interrupt.is_some())
    }
}

#[derive(Default)]
pub struct Thread {
    pub session: Session,
    pub reply_preview: String,
    pub turn: Option<Turn>,
    pub goal: Option<Goal>,
    pub(crate) goal_status: Option<String>,
    pub activity_revision: u64,
    pub progress_revision: u64,
    pub(crate) queue: Queue,
    pub(crate) queued_uploads: std::collections::HashMap<String, Vec<tempfile::TempPath>>,
    pub recovery: Option<Recovery>,
    pub(crate) disconnected: bool,
}

impl Thread {
    pub(crate) fn version(&self) -> u64 {
        self.activity_revision.max(self.progress_revision)
    }

    pub(crate) fn set_goal(&mut self, goal: Option<Goal>) {
        self.goal_status = goal.as_ref().map(|g| g.status.clone());
        self.goal = goal;
    }

    pub(crate) fn release_activity(&mut self) {
        self.goal = None;
        if let Some(run) = &mut self.turn
            && run.queued
        {
            run.queue = None;
        }
    }

    pub(crate) fn accept_upload(&mut self, client: &str) {
        if let Some(paths) = self.queued_uploads.remove(client)
            && let Some(run) = self.turn.as_mut().filter(|r| r.busy)
        {
            run.uploads.extend(paths);
        }
    }

    pub(crate) fn managed(&self) -> bool {
        self.turn.as_ref().is_some_and(|t| t.local) && self.watching()
    }

    pub(crate) fn needs_sync(&self) -> bool {
        self.disconnected || self.queue.retry
    }

    pub(crate) fn owned(&self) -> bool {
        self.turn.as_ref().is_some_and(|t| t.local && t.busy)
    }

    pub fn has_active_goal(&self) -> bool {
        self.goal_status.as_deref() == Some("active")
    }

    pub fn has_queued_messages(&self) -> bool {
        self.turn.as_ref().is_some_and(|turn| turn.queued)
    }

    pub fn watching(&self) -> bool {
        if self.needs_sync() || self.session.busy {
            return true;
        }
        let Some(turn) = &self.turn else {
            return false;
        };
        if turn.busy {
            return true;
        }
        if !turn.local || turn.stopped {
            return false;
        }
        self.queue.pending || turn.queued || turn.error.is_empty() && self.has_active_goal()
    }

    pub(crate) fn begin(&mut self, id: &str, question: &str) -> Option<Turn> {
        self.session.busy = true;
        self.session.waiting = false;
        self.session.updated = now();
        self.queue.invalidate();
        self.disconnected = false;
        self.turn.replace(Turn {
            id: id.into(),
            question: question.into(),
            busy: true,
            local: true,
            ..Default::default()
        })
    }
    pub(crate) fn finish(&mut self, error: &str, stopped: bool) {
        if let Some(t) = self.turn.as_mut().filter(|t| t.busy) {
            t.uploads.clear();
            t.busy = false;
            t.saved_progress = t.progress_count();
            t.progress = Vec::new();
            t.stopped = stopped;
            t.error = error.into();
            t.interrupt = None;
            t.approvals.clear();
            self.session.busy = false;
            self.session.waiting = false;
            self.session.updated = now();
        }
    }
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
pub enum Control {
    Approve { id: String, allow: bool },
    Stop { turn: String },
}

impl Engine {
    pub async fn control(&self, key: &str, action: Control) -> Result<()> {
        let (name, id) = key.split_once(':').context("Missing thread.")?;
        let (local, turn) = {
            let mut store = self.store.lock();
            let thread = store
                .threads
                .get_mut(key)
                .context("Request no longer available.")?;
            let run = thread
                .turn
                .as_mut()
                .context("This action is no longer available.")?;
            let turn = match action {
                Control::Approve { id, allow } => {
                    ensure!(
                        run.approvals.front().is_some_and(|a| a.id == id),
                        "This approval is no longer available."
                    );
                    let approval = run.approvals.pop_front().unwrap();
                    thread.session.waiting = !run.approvals.is_empty();
                    let _ = approval.reply.send(allow);
                    store.changed(key);
                    return Ok(());
                }
                Control::Stop { turn } => turn,
            };
            ensure!(turn == run.id, "This action is no longer available.");
            if let Some(stop) = run.interrupt.take() {
                let _ = stop.send(());
                store.changed(key);
                return Ok(());
            }
            ensure!(run.can_stop(), "This action is no longer available.");
            (run.local, turn)
        };
        let api = self
            .codex
            .get(name)
            .context("This action is no longer available.")?;
        api.execute("turn/interrupt", json!({"threadId":id,"turnId":turn}))
            .await?;
        if !local {
            let mut store = self.store.lock();
            if let Some(t) = store.threads.get_mut(key)
                && t.turn.as_ref().is_some_and(|r| turn == r.id && !r.local)
            {
                t.turn = None;
                store.changed(key);
            }
        }
        Ok(())
    }
}
