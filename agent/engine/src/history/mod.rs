mod activity;
pub(crate) use activity::Observation;
mod archive;
mod directory;
mod load;
mod older;
mod subscription;
use crate::{
    Event, EventKind,
    codex::goals::Goal,
    now,
    turn::{Image, Session, Thread, Turn},
};
use anyhow::{Context, Result};
use indexmap::IndexMap;
pub use load::History;
pub use older::Summary;
use std::{
    collections::HashMap,
    sync::{Arc, LazyLock},
};
pub use subscription::Subscription;

pub const PAGE: usize = 16;

#[derive(Default, Clone)]
pub struct Exchange {
    pub id: String,
    pub previous: Option<String>,
    body: Option<Arc<Body>>,
    approval: Option<String>,
    pub files: Vec<String>,
    pub uploads: Vec<std::path::PathBuf>,
    pub state: State,
    pub key: String,
    pub cwd: String,
    pub turn: String,
    pub error: String,
    pub parent: String,
    pub created: u64,
    pub completed: Option<u64>,
    pub duration_ms: Option<u64>,
    pub progress_count: usize,
    pub revision: u64,
    pub seq: u64,
    pub answered: u64,
}

#[derive(Default, Clone)]
pub struct Body {
    pub text: String,
    pub answer: String,
    pub images: Vec<Image>,
    pub quote: String,
    pub steers: Vec<String>,
}

impl Body {
    fn reply_preview(&self) -> &str {
        let text = self.answer.trim_start();
        if text.is_empty() && self.images.iter().any(|image| image.generated) {
            return "Image";
        }
        &text[..text.floor_char_boundary(512)]
    }
}

impl Exchange {
    pub fn status(&self, thread: Option<&Thread>) -> State {
        if thread.is_some_and(Thread::needs_sync) {
            State::Reconnecting
        } else {
            self.state
        }
    }

    pub fn body(&self) -> &Body {
        static EMPTY: LazyLock<Body> = LazyLock::new(Body::default);
        self.body.as_deref().unwrap_or(&EMPTY)
    }

    pub fn loaded(&self) -> bool {
        self.body.is_some()
    }

    fn body_mut(&mut self) -> &mut Body {
        Arc::make_mut(self.body.get_or_insert_default())
    }

    pub(crate) fn new(id: String, text: String) -> Self {
        Self {
            id,
            body: Some(Arc::new(Body {
                text,
                ..Body::default()
            })),
            created: now(),
            ..Self::default()
        }
    }
    fn prompt(&mut self, question: &str) {
        let mut parts = question.split("\nShared file: ");
        let mut text = parts.next().unwrap_or_default();
        self.uploads = parts.map(Into::into).collect();
        if (!self.uploads.is_empty() || self.body().images.iter().any(|image| !image.generated))
            && let Some((body, names)) = text.rsplit_once("\n\n")
        {
            self.files = names.lines().map(str::to_owned).collect();
            text = body;
        } else if !self.files.is_empty() {
            text = text
                .strip_suffix(&format!("\n\n{}", self.files.join("\n")))
                .unwrap_or(text);
        }
        if let Some((quote, body)) = text
            .strip_prefix("Quoted passage:\n")
            .and_then(|rest| rest.rsplit_once("\n\n"))
        {
            self.body_mut().quote = quote.into();
            text = body;
        }
        self.body_mut().text = text.into();
    }

    fn unload(&mut self) {
        if !self.active()
            && !self.turn.is_empty()
            && (self.state != State::Failed || self.turn != self.id)
        {
            self.body = None;
        }
    }

    fn load(&mut self, turn: Turn) {
        self.progress_count = turn.progress_count();
        self.body = Some(Arc::new(Body {
            steers: turn.steers,
            images: turn.images,
            answer: if self.state == State::Ready {
                turn.answer
            } else {
                String::new()
            },
            ..Body::default()
        }));
        self.prompt(&turn.question);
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
            completed: (!turn.busy)
                .then(|| turn.created.saturating_add(turn.duration_ms.unwrap_or(0))),
            duration_ms: turn.duration_ms,
            seq: turn.created * 1000,
            state: state(&turn),
            error: turn.error.clone(),
            ..Self::default()
        };
        row.load(turn);
        row
    }
    fn thread(&self, local: bool, session: &Session, goal: Option<Goal>) -> Thread {
        let busy = self.active();
        Thread {
            reply_preview: self.body().reply_preview().into(),
            session: Session {
                title: if session.title.is_empty() {
                    crate::turn::title(&self.body().text)
                } else {
                    session.title.clone()
                },
                busy,
                updated: self.created,
                ..session.clone()
            },
            disconnected: local
                && (busy
                    || self.state == State::Stopped
                    || goal.as_ref().is_some_and(|g| g.status == "active")),
            goal_status: goal.as_ref().map(|g| g.status.clone()),
            goal,
            turn: Some(Turn {
                id: self.turn.clone(),
                duration_ms: self.duration_ms,
                saved_progress: self.progress_count,
                local,
                error: self.error.clone(),
                stopped: self.state == State::Stopped,
                busy,
                ..Default::default()
            }),
            ..Default::default()
        }
    }

    pub fn active(&self) -> bool {
        self.state == State::Working
    }
}

#[derive(Clone, Copy, Default, PartialEq, serde::Serialize)]
#[serde(rename_all = "camelCase")]
pub enum State {
    #[default]
    Working,
    Ready,
    Stopped,
    Failed,
    Reconnecting,
}

fn state(turn: &Turn) -> State {
    if turn.busy {
        State::Working
    } else if turn.stopped {
        State::Stopped
    } else if !turn.error.is_empty() {
        State::Failed
    } else {
        State::Ready
    }
}

#[derive(Default)]
pub struct HistoryLog {
    pub summary_revision: u64,
    pub rows: IndexMap<String, Exchange>,
    pub latest: IndexMap<String, String>,
    pub subscribers: HashMap<String, usize>,
    cursors: HashMap<String, String>,
    pub failure: Option<String>,
}

impl HistoryLog {
    pub(super) fn retain_active(&mut self, threads: &HashMap<String, Thread>) {
        if threads.is_empty() {
            *self = Self::default();
            return;
        }
        self.latest.retain(|key, _| threads.contains_key(key));
        self.rows.retain(|_, row| threads.contains_key(&row.key));
        self.cursors.retain(|key, _| threads.contains_key(key));
        self.failure = None;
    }

    pub fn has_earlier(&self, row: &Exchange) -> bool {
        row.previous.is_some()
            || self.cursors.contains_key(&row.key)
            || self
                .rows
                .values()
                .rev()
                .any(|r| r.key == row.key && r.id != row.id)
    }

    pub fn row(&self, id: &str) -> Result<&Exchange> {
        self.rows.get(id).context("Original message unavailable.")
    }

    pub(crate) fn track(&mut self, mut row: Exchange, key: &str, cwd: &str) {
        row.key = key.into();
        row.cwd = cwd.into();
        row.seq = (row.created * 1000).max(self.rows.values().last().map_or(0, |r| r.seq + 1));
        row.previous = self.latest.shift_remove(key);
        self.latest.insert(key.into(), row.id.clone());
        if let Some(id) = &row.previous {
            self.rows[id].unload();
        }
        self.rows.insert(row.id.clone(), row);
    }

    pub(crate) fn sync(
        &mut self,
        thread: &mut Thread,
        revision: u64,
        events: &tokio::sync::broadcast::Sender<Event>,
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
                Exchange::new(id.clone(), turn.question.clone()),
                key,
                &thread.session.cwd,
            );
        }
        let row = &mut self.rows[&id];
        let approval = turn.approvals.front().map(|a| a.id.clone());
        let event = if let Some(next) = turn.approvals.front()
            && row.approval != approval
        {
            Some(EventKind::ApprovalRequested {
                id: next.id.clone(),
                text: next.text.clone(),
            })
        } else if row.active() && !turn.busy {
            Some(if turn.stopped {
                EventKind::Stopped
            } else if turn.error.is_empty() {
                EventKind::Completed
            } else {
                EventKind::Failed(turn.error.clone())
            })
        } else {
            None
        };
        if let Some(kind) = event {
            let _ = events.send(Event {
                session: key.clone(),
                request: id.clone(),
                turn: turn.id.clone(),
                title: thread.session.title.clone(),
                kind,
            });
        }
        row.approval = approval;
        row.revision = revision;
        row.duration_ms = turn.duration_ms;
        row.progress_count = turn.progress_count();
        if row.active() && !turn.busy {
            row.completed = Some(now());
        }
        row.state = state(turn);
        row.turn.clone_from(&turn.id);
        row.error.clone_from(&turn.error);
        if turn.busy && turn.images.len() > row.body().images.len() {
            row.body_mut().images.clone_from(&turn.images);
        }
        if row.body.as_ref().is_some_and(|body| body.text.is_empty()) {
            row.prompt(&turn.question);
        }
        if turn.busy || !turn.steers.is_empty() {
            row.body_mut().steers.clone_from(&turn.steers);
        }
        if row.state == State::Ready {
            if !turn.images.is_empty() {
                row.body_mut().images = std::mem::take(&mut turn.images);
            }
            if !turn.answer.is_empty() {
                row.body_mut().answer = std::mem::take(&mut turn.answer);
                row.answered = revision;
            }
            if let Some(body) = &row.body {
                body.reply_preview().clone_into(&mut thread.reply_preview);
            }
        }
        if !turn.busy {
            turn.question = String::new();
            turn.answer = String::new();
            turn.images = Vec::new();
            turn.steers = Vec::new();
            if !self.subscribers.contains_key(key) {
                row.unload();
            }
        }
    }

    pub fn recent(&self) -> impl Iterator<Item = &Exchange> {
        self.latest.values().rev().map(|id| &self.rows[id])
    }
}
