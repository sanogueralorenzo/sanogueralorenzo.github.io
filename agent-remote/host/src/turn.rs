use crate::now;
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
    pub queue: Option<Vec<Value>>,
    pub approvals: VecDeque<Approval>,
    pub interrupt: Option<oneshot::Sender<()>>,
    pub interruptible: bool,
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
    pub fn view(&self, delta: Option<&str>) -> Value {
        let mut value = json!({"id":self.id,"question":self.question,"answer":delta.unwrap_or(&self.answer),"steers":self.steers,
            "busy":self.busy,"stopped":self.stopped,"error":self.error,"canStop":self.can_stop()});
        if let Some(a) = self.approvals.front() {
            value["approval"] = json!(a.text);
            value["approvalId"] = json!(a.id);
        }
        if delta.is_none()
            && (self.busy || self.stopped)
            && let Some(queue) = &self.queue
        {
            value["queue"] = json!(queue);
        }
        value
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
    pub goal: Value,
    pub version: u64,
    pub queue_revision: u64,
    pub queue_pending: bool,
}

impl Thread {
    pub fn owned(&self) -> bool {
        self.turn.as_ref().is_some_and(|t| t.local && t.busy)
    }
    pub fn watching(&self) -> bool {
        self.session.busy
            || self.turn.as_ref().is_some_and(|t| {
                t.busy
                    || t.local
                        && !t.stopped
                        && (self.queue_pending
                            || t.queue.as_ref().is_some_and(|q| !q.is_empty())
                            || t.error.is_empty() && self.goal["status"] == "active")
            })
    }
    pub fn begin(&mut self, id: &str, question: &str) -> Option<Turn> {
        self.session.busy = true;
        self.session.waiting = false;
        self.session.updated = now();
        self.queue_revision += 1;
        self.queue_pending = false;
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
