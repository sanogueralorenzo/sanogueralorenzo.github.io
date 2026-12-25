use crate::{
    Host,
    server::{Action, Input},
};
use crate::{
    codex::{goals::Goal, messages::Queued},
    now,
    queue::{Queue, Recovery},
};
use anyhow::{Context, Result, ensure};
use serde::Serialize;
use serde_json::{Value, json};
use std::collections::VecDeque;
use tokio::sync::oneshot;

#[derive(Clone, Debug, Default, Serialize, PartialEq)]
pub struct Session {
    pub key: String,
    pub cwd: String,
    pub title: String,
    pub updated: u64,
    pub busy: bool,
    pub waiting: bool,
    pub pinned: bool,
}

pub struct Approval {
    pub id: String,
    pub text: String,
    pub reply: oneshot::Sender<bool>,
}

#[derive(Default)]
pub struct Turn {
    pub id: String,
    pub question: String,
    pub steers: Vec<String>,
    pub answer: String,
    pub busy: bool,
    pub stopped: bool,
    pub error: String,
    pub local: bool,
    pub part: String,
    pub queue: Option<Vec<Queued>>,
    pub approvals: VecDeque<Approval>,
    pub interrupt: Option<oneshot::Sender<()>>,
    pub interruptible: bool,
}

#[derive(Serialize, PartialEq)]
#[serde(rename_all = "camelCase")]
pub struct TurnView<'a> {
    id: &'a str,
    question: &'a str,
    answer: &'a str,
    steers: &'a [String],
    busy: bool,
    stopped: bool,
    error: &'a str,
    can_stop: bool,
    #[serde(skip_serializing_if = "Option::is_none")]
    approval: Option<&'a str>,
    #[serde(skip_serializing_if = "Option::is_none")]
    approval_id: Option<&'a str>,
    #[serde(skip_serializing_if = "Option::is_none")]
    queue: Option<&'a [Queued]>,
}

impl Turn {
    pub fn write(&mut self, part: &str, text: &str, replace: bool) {
        if !self.busy {
            return;
        }
        if replace || self.part != part {
            self.answer.clear();
            self.part = part.into();
        }
        self.answer.push_str(text);
    }
    pub fn can_stop(&self) -> bool {
        self.busy && (self.interruptible || self.interrupt.is_some())
    }
    pub fn view<'a>(&'a self, delta: Option<&'a str>) -> TurnView<'a> {
        let approval = self.approvals.front();
        TurnView {
            id: &self.id,
            question: &self.question,
            answer: delta.unwrap_or(&self.answer),
            steers: &self.steers,
            busy: self.busy,
            stopped: self.stopped,
            error: &self.error,
            can_stop: self.can_stop(),
            approval: approval.map(|a| a.text.as_str()),
            approval_id: approval.map(|a| a.id.as_str()),
            queue: self
                .queue
                .as_deref()
                .filter(|_| delta.is_none() && (self.busy || self.stopped)),
        }
    }
    pub fn notification(&self) -> Value {
        let (event, outcome, text) = if let Some(a) = self.approvals.front() {
            (&a.id, "approval", a.text.as_str())
        } else if !self.error.trim().is_empty() {
            (&self.id, "error", self.error.trim())
        } else {
            (
                &self.id,
                "finished",
                if self.answer.trim().is_empty() {
                    &self.question
                } else {
                    self.answer.trim()
                },
            )
        };
        json!({"event":event,"outcome":outcome,"preview":text.chars().take(420).collect::<String>()})
    }
}

#[derive(Default)]
pub struct Thread {
    pub session: Session,
    pub turn: Option<Turn>,
    pub goal: Option<Goal>,
    pub version: u64,
    pub queue: Queue,
    pub recovery: Option<Recovery>,
    pub disconnected: bool,
}

impl Thread {
    pub fn removable(&self) -> bool {
        !self.watching()
            && self.recovery.is_none()
            && now().saturating_sub(self.session.updated) > 30000
    }

    pub fn managed(&self) -> bool {
        self.turn.as_ref().is_some_and(|t| t.local) && self.watching()
    }
    pub fn needs_sync(&self) -> bool {
        self.disconnected || self.queue.retry
    }
    pub fn owned(&self) -> bool {
        self.turn.as_ref().is_some_and(|t| t.local && t.busy)
    }
    pub fn watching(&self) -> bool {
        self.needs_sync()
            || self.session.busy
            || self.turn.as_ref().is_some_and(|t| {
                t.busy
                    || t.local
                        && !t.stopped
                        && (self.queue.pending
                            || t.queue.as_ref().is_some_and(|q| !q.is_empty())
                            || t.error.is_empty()
                                && self.goal.as_ref().is_some_and(|g| g.status == "active"))
            })
    }
    pub fn begin(&mut self, id: &str, question: &str) -> Option<Turn> {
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
    pub fn finish(&mut self, error: &str, stopped: bool) {
        if let Some(t) = self.turn.as_mut().filter(|t| t.busy) {
            t.busy = false;
            t.stopped = stopped;
            t.error = error.into();
            if stopped {
                t.queue = None;
            }
            t.interrupt = None;
            t.approvals.clear();
            self.session.busy = false;
            self.session.waiting = false;
            self.session.updated = now();
        }
    }
}

impl Host {
    pub async fn control(&self, input: Input) -> Result<()> {
        let key = &input.key;
        let action = input.action;
        let (name, id) = key.split_once(':').context("Missing thread.")?;
        let local = {
            let mut store = self.store.lock();
            let thread = store
                .threads
                .get_mut(key)
                .context("Session no longer available.")?;
            let run = thread
                .turn
                .as_mut()
                .context("This action is no longer available.")?;
            if action == Action::Approve {
                ensure!(
                    run.approvals
                        .front()
                        .is_some_and(|a| input.approval_id.as_deref() == Some(&a.id)),
                    "This approval is no longer available."
                );
                let approval = run.approvals.pop_front().unwrap();
                thread.session.waiting = !run.approvals.is_empty();
                let _ = approval.reply.send(input.allow);
                store.changed(key, true);
                return Ok(());
            }
            ensure!(
                input.turn.as_deref() == Some(&run.id),
                "This action is no longer available."
            );
            if let Some(stop) = run.interrupt.take() {
                let _ = stop.send(());
                store.changed(key, false);
                return Ok(());
            }
            ensure!(run.can_stop(), "This action is no longer available.");
            run.local
        };
        let api = self
            .codex
            .get(name)
            .context("This action is no longer available.")?;
        api.execute("turn/interrupt", json!({"threadId":id,"turnId":input.turn}))
            .await?;
        if !local {
            let mut store = self.store.lock();
            if let Some(t) = store.threads.get_mut(key)
                && t.turn
                    .as_ref()
                    .is_some_and(|r| input.turn.as_deref() == Some(&r.id) && !r.local)
            {
                t.turn = None;
                store.changed(key, false);
            }
        }
        Ok(())
    }
}
