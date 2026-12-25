mod history;
use crate::{
    Access,
    codex::goals::Goal,
    now,
    sessions::Store,
    turn::{Image, Session, Thread, Turn},
};
use anyhow::{Context, Result};
use indexmap::IndexMap;
use serde_json::{Value, json};
use std::collections::HashMap;

pub const PAGE: usize = 10;

#[derive(Default, Clone)]
pub struct Row {
    pub id: String,
    pub text: String,
    pub prefix: String,
    pub images: Vec<Image>,
    unloaded: bool,
    pub quote: String,
    pub file: String,
    pub state: String,
    pub key: String,
    pub cwd: String,
    pub turn: String,
    pub answer: String,
    pub error: String,
    pub steers: Vec<String>,
    pub goal: Option<Goal>,
    pub parent: String,
    pub created: u64,
    pub revision: u64,
    pub seq: u64,
    answered: u64,
    queued: bool,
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
        self.text = format!("{}{}", self.prefix, text);
    }

    fn content(&mut self, turn: Turn) {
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
            seq: turn.created * 1000,
            state: state(&turn).into(),
            error: turn.error.clone(),
            ..Self::default()
        };
        row.content(turn);
        row
    }
    fn thread(&self) -> Thread {
        let codex = self.key.starts_with("codex");
        let busy = self.active();
        Thread {
            session: Session {
                key: self.key.clone(),
                cwd: self.cwd.clone(),
                busy,
                updated: self.created,
                ..Default::default()
            },
            goal: self.goal.clone(),
            disconnected: busy
                || codex && self.state == "stopped"
                || self.goal.as_ref().is_some_and(|g| g.status == "active"),
            turn: Some(Turn {
                id: self.turn.clone(),
                local: true,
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
    folders: HashMap<String, String>,
    cursors: HashMap<String, (u64, Option<String>)>,
    pub failure: Option<String>,
}

impl Feed {
    pub fn open(access: &Access) -> Result<Self> {
        let folders: HashMap<String, String> = access.read("threads.json")?;
        let cursors = folders
            .keys()
            .map(|key| (key.clone(), (u64::MAX, None)))
            .collect();
        Ok(Self {
            folders,
            cursors,
            ..Self::default()
        })
    }

    pub fn remember(&mut self, access: &Access, key: &str, cwd: &str) -> Result<()> {
        self.folders.insert(key.into(), cwd.into());
        access.write("threads.json", &self.folders)
    }

    pub fn row(&self, id: &str) -> Result<&Row> {
        self.rows.get(id).context("Original message unavailable.")
    }

    pub fn track(&mut self, mut row: Row, key: &str, cwd: &str, revision: u64) {
        row.key = key.into();
        row.cwd = cwd.into();
        row.state = "working".into();
        row.seq = (row.created * 1000).max(self.rows.values().last().map_or(0, |r| r.seq + 1));
        let id = row.id.clone();
        self.rows.insert(id.clone(), row);
        self.trim();
        if let Some(previous) = self.latest.insert(key.into(), id) {
            let old = &mut self.rows[&previous];
            if old.goal.is_some() || old.state == "stopped" || old.active() || old.queued {
                old.revision = revision;
            }
        }
    }

    pub fn sync(&mut self, thread: &mut Thread, revision: u64) {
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
                revision,
            );
        }
        let row = &mut self.rows[&id];
        row.queued = turn.queue.as_ref().is_some_and(|q| !q.is_empty());
        row.revision = revision;
        row.state = state(turn).into();
        row.turn.clone_from(&turn.id);
        row.error.clone_from(&turn.error);
        row.goal.clone_from(&thread.goal);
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
        }
    }

    fn trim(&mut self) {
        let end = self.rows.len().saturating_sub(PAGE);
        for row in self.rows[..end].values_mut() {
            if row.state != "ready" || row.unloaded || row.goal.is_some() || row.queued {
                continue;
            }
            row.text = String::new();
            row.answer = String::new();
            row.quote = String::new();
            row.images = vec![];
            row.steers = vec![];
            row.unloaded = true;
        }
    }
}

impl Store {
    pub fn view(&self, row: &Row, since: u64) -> Value {
        let current = self.feed.latest.get(&row.key) == Some(&row.id);
        let thread = self.threads.get(&row.key).filter(|_| current);
        let turn = thread.and_then(|t| t.turn.as_ref());
        let state = if thread.is_some_and(|t| t.needs_sync()) {
            "reconnecting"
        } else {
            &row.state
        };
        let mut data = json!({"id":row.id,"seq":row.seq,"text":row.text,"quote":row.quote,"file":row.file,"state":state,
            "error":row.error, "images":row.images.iter().map(|i|if i.generated {"generated"} else {"upload"}).collect::<Vec<_>>(),
            "steers":row.steers,"turn":turn.map(|r|&r.id),
            "approval":turn.and_then(|r|r.approvals.front()).map(|a|json!({"id":a.id,"text":a.text})),
            "queue":turn.and_then(|r|r.queue.as_ref()),"recovery":thread.and_then(|t|t.recovery.as_ref()),
            "codex":row.key.starts_with("codex"),"goal":thread.and_then(|t|t.goal.as_ref()),
            "canStop":turn.is_some_and(Turn::can_stop),"parent":row.parent,"created":row.created});
        if since == 0 || row.answered > since || row.answer.is_empty() {
            data["answer"] = json!(row.answer);
        }
        data
    }
}
