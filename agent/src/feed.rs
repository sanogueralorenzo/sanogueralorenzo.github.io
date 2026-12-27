mod activity;
mod history;
mod updates;
mod viewing;
use crate::{
    codex::goals::Goal,
    now,
    sessions::Store,
    turn::{Image, Session, Thread, Turn},
};
use anyhow::{Context, Result};
pub use history::History;
use indexmap::IndexMap;
use serde_json::{Value, json};
use std::collections::HashMap;

const PAGE: usize = 10;

#[derive(Default, Clone)]
pub struct Row {
    pub id: String,
    previous: Option<String>,
    pub text: String,
    pub images: Vec<Image>,
    unloaded: bool,
    approval: Option<String>,
    pub quote: String,
    pub file: String,
    pub upload: String,
    pub state: String,
    pub key: String,
    pub cwd: String,
    pub turn: String,
    pub answer: String,
    pub error: String,
    pub steers: Vec<String>,
    pub parent: String,
    pub created: u64,
    duration_ms: Option<u64>,
    progress_count: usize,
    pub revision: u64,
    pub seq: u64,
    answered: u64,
}

impl Row {
    pub fn new(id: String, text: String) -> Self {
        Self {
            id,
            text,
            created: now(),
            ..Self::default()
        }
    }
    fn prompt(&mut self, question: &str) {
        let path = question.rsplit_once("\nShared file: ");
        if let Some((_, file)) = path {
            self.upload = file.into();
        }
        let mut text = path.map_or(question, |(body, _)| body);
        if (path.is_some() || self.images.iter().any(|image| !image.generated))
            && let Some((body, file)) = text.rsplit_once("\n\n")
        {
            self.file = file.into();
            text = body;
        } else if !self.file.is_empty() {
            text = text
                .strip_suffix(&format!("\n\n{}", self.file))
                .unwrap_or(text);
        }
        if let Some((quote, body)) = text
            .strip_prefix("Quoted passage:\n")
            .and_then(|rest| rest.rsplit_once("\n\n"))
        {
            self.quote = quote.into();
            text = body;
        }
        self.text = text.into();
    }

    fn unload(&mut self) {
        if self.state != "ready" || self.unloaded || self.turn.is_empty() {
            return;
        }
        self.text = String::new();
        self.answer = String::new();
        self.quote = String::new();
        self.images = vec![];
        self.steers = vec![];
        self.unloaded = true;
    }

    fn content(&mut self, turn: Turn) {
        self.progress_count = turn.progress_count();
        self.steers = turn.steers;
        self.images = turn.images;
        self.prompt(&turn.question);
        if self.state == "ready" {
            self.answer = turn.answer;
        }
        self.unloaded = false;
    }

    fn from_turn(key: &str, cwd: &str, turn: Turn) -> Self {
        let (id, parent) = turn
            .client_id
            .as_deref()
            .and_then(|v| v.strip_prefix("agent-"))
            .and_then(|v| v.split_once(':'))
            .unwrap_or((&turn.id, ""));
        let mut row = Self {
            id: id.to_owned(),
            parent: parent.to_owned(),
            key: key.into(),
            cwd: cwd.into(),
            turn: turn.id.clone(),
            created: turn.created,
            duration_ms: turn.duration_ms,
            seq: turn.created * 1000,
            state: state(&turn).into(),
            error: turn.error.clone(),
            ..Self::default()
        };
        row.content(turn);
        row
    }
    fn thread(&self, local: bool, session: &Session, goal: Option<Goal>) -> Thread {
        let busy = self.active();
        Thread {
            session: Session {
                title: if session.title.is_empty() {
                    crate::turn::title(&self.text)
                } else {
                    session.title.clone()
                },
                busy,
                updated: self.created,
                ..session.clone()
            },
            disconnected: local
                && (busy
                    || self.state == "stopped"
                    || goal.as_ref().is_some_and(|g| g.status == "active")),
            goal_status: goal.as_ref().map(|g| g.status.clone()),
            goal,
            turn: Some(Turn {
                id: self.turn.clone(),
                duration_ms: self.duration_ms,
                saved_progress: self.progress_count,
                local,
                error: self.error.clone(),
                stopped: self.state == "stopped",
                busy,
                ..Default::default()
            }),
            ..Default::default()
        }
    }

    pub fn active(&self) -> bool {
        self.state == "working"
    }
}

fn state(turn: &Turn) -> &'static str {
    if turn.busy {
        "working"
    } else if turn.stopped {
        "stopped"
    } else if !turn.error.is_empty() {
        "failed"
    } else {
        "ready"
    }
}

#[derive(Default)]
pub struct Feed {
    pub rows: IndexMap<String, Row>,
    pub latest: HashMap<String, String>,
    pub viewers: HashMap<String, usize>,
    cursors: HashMap<String, String>,
    pub failure: Option<String>,
}

impl Feed {
    pub fn row(&self, id: &str) -> Result<&Row> {
        self.rows.get(id).context("Original message unavailable.")
    }

    pub fn track(&mut self, mut row: Row, key: &str, cwd: &str) {
        row.key = key.into();
        row.cwd = cwd.into();
        row.state = "working".into();
        row.seq = (row.created * 1000).max(self.rows.values().last().map_or(0, |r| r.seq + 1));
        row.previous = self.latest.insert(key.into(), row.id.clone());
        self.rows.insert(row.id.clone(), row);
        self.trim();
    }

    pub fn sync(
        &mut self,
        thread: &mut Thread,
        revision: u64,
        alerts: &tokio::sync::mpsc::UnboundedSender<Value>,
    ) {
        let key = &thread.session.key;
        let Some(mut id) = self.latest.get(key).cloned() else {
            return;
        };
        let Some(turn) = &mut thread.turn else { return };
        let prev = &self.rows[&id];
        if turn.busy && !prev.active() && turn.id != prev.turn {
            id = turn.id.clone();
            self.track(
                Row::new(id.clone(), turn.question.clone()),
                key,
                &thread.session.cwd,
            );
        }
        let row = &mut self.rows[&id];
        let approval = turn.approvals.front().map(|a| a.id.clone());
        let event = if approval.is_some() && row.approval != approval {
            Some("Approval needed")
        } else if row.active() && !turn.busy && !turn.stopped {
            Some(if turn.error.is_empty() {
                "Finished"
            } else {
                "Failed"
            })
        } else {
            None
        };
        if let Some(event) = event {
            let _ = alerts.send(json!({"id":id,"status":event,"title":thread.session.title}));
        }
        row.approval = approval;
        row.revision = revision;
        row.duration_ms = turn.duration_ms;
        row.progress_count = turn.progress_count();
        row.state = state(turn).into();
        row.turn.clone_from(&turn.id);
        row.error.clone_from(&turn.error);
        if row.text.is_empty() && !row.unloaded {
            row.prompt(&turn.question);
        }
        if turn.busy || !turn.steers.is_empty() {
            row.steers.clone_from(&turn.steers);
        }
        if row.state == "ready" {
            if !turn.images.is_empty() {
                row.images = std::mem::take(&mut turn.images);
            }
            if !turn.answer.is_empty() {
                row.answer = std::mem::take(&mut turn.answer);
                row.answered = revision;
            }
            turn.question = String::new();
            turn.steers = Vec::new();
            if !self.viewers.contains_key(key) {
                row.unload();
            }
        }
    }

    pub fn recent(&self) -> impl Iterator<Item = &Row> {
        self.rows
            .values()
            .rev()
            .filter(|row| self.latest.get(&row.key) == Some(&row.id))
    }

    fn trim(&mut self) {
        for row in self.rows.values_mut() {
            if self.latest.get(&row.key) != Some(&row.id) || !self.viewers.contains_key(&row.key) {
                row.unload();
            }
        }
    }
}

impl Store {
    pub fn view(&self, row: &Row, since: u64, config: &crate::Config) -> Value {
        let current = self.feed.latest.get(&row.key) == Some(&row.id);
        let session = self.threads.get(&row.key);
        let thread = session.filter(|_| current);
        let turn = thread.and_then(|t| t.turn.as_ref());
        let goal = thread
            .and_then(|t| t.goal.as_ref())
            .filter(|g| g.status != "complete");
        let state = if thread.is_some_and(|t| t.needs_sync()) {
            "reconnecting"
        } else {
            &row.state
        };
        let earlier = current
            && (self.feed.cursors.contains_key(&row.key)
                || self
                    .feed
                    .rows
                    .values()
                    .rev()
                    .any(|r| r.key == row.key && r.id != row.id));
        let (project, configured) = config.project_label(&row.cwd);
        let mut data = json!({
            "id": row.id,
            "earlier": earlier,
            "previous": row.previous,
            "session": row.key,
            "unread": session.and_then(|s| s.session.unread.as_deref()),
            "project": project,
            "configuredProject": configured,
            "title": session.map(|t| &t.session.title),
            "model": thread.and_then(|t| t.session.settings.model.as_deref()),
            "effort": thread.and_then(|t| t.session.settings.effort.as_deref()),
            "progress": turn.filter(|t| t.busy).and_then(|t| t.progress.last()),
            "progressCount": row.progress_count,
            "durationMs": row.duration_ms,
            "text": row.text,
            "quote": row.quote,
            "file": row.file,
            "uploaded": !row.upload.is_empty(),
            "state": state,
            "error": row.error,
            "images": row.images.iter().map(|i| if i.generated { "generated" } else { "upload" }).collect::<Vec<_>>(),
            "steers": row.steers,
            "turn": turn.map(|r| &r.id),
            "approval": turn.and_then(|r| r.approvals.front()).map(|a| json!({"id": a.id, "text": a.text})),
            "queue": turn.and_then(|r| r.queue.as_ref()),
            "recovery": thread.and_then(|t| t.recovery.as_ref()),
            "codex": row.key.starts_with("codex"),
            "goal": goal,
            "canStop": turn.is_some_and(Turn::can_stop),
            "parent": row.parent,
            "created": row.created,
        });
        if since == 0 || row.answered > since || row.answer.is_empty() {
            data["answer"] = json!(row.answer);
        }
        data
    }
}
