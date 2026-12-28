use super::{Row, State};
use crate::{
    Config, Host,
    queue::Recovery,
    turn::{Session, Thread, Turn},
};
use anyhow::{Context, Result};
use axum::{
    Json,
    response::{IntoResponse, Response},
};
use serde::Serialize;
use std::path::Path;

#[derive(Serialize)]
pub(super) struct Progress<'a> {
    id: &'a str,
    text: Option<&'a String>,
    count: usize,
}

impl<'a> Progress<'a> {
    pub(super) fn since(row: &'a Row, thread: &'a Thread, since: u64) -> Option<Self> {
        if thread.progress_revision <= since {
            return None;
        }
        let turn = thread.turn.as_ref().filter(|turn| turn.busy)?;
        Some(Self {
            id: &row.id,
            text: turn.progress.last(),
            count: turn.progress_count(),
        })
    }
}

#[derive(Serialize)]
struct Approval<'a> {
    id: &'a str,
    text: &'a str,
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub(super) struct Message<'a> {
    id: &'a str,
    earlier: bool,
    previous: Option<&'a str>,
    session: &'a str,
    unread: Option<&'a str>,
    project: &'a str,
    configured_project: bool,
    title: &'a str,
    model: Option<&'a str>,
    effort: Option<&'a str>,
    progress: Option<&'a str>,
    progress_count: usize,
    duration_ms: Option<u64>,
    text: &'a str,
    quote: &'a str,
    file: &'a str,
    upload_extension: Option<&'a str>,
    state: State,
    error: &'a str,
    images: Vec<&'static str>,
    steers: &'a [String],
    turn: Option<&'a str>,
    approval: Option<Approval<'a>>,
    recovery: Option<&'a Recovery>,
    codex: bool,
    can_stop: bool,
    parent: &'a str,
    created: u64,
    completed: Option<u64>,
    deferred: bool,
    #[serde(skip_serializing_if = "Option::is_none")]
    answer: Option<&'a str>,
}

impl Row {
    pub(super) fn view<'a>(
        &'a self,
        config: &'a Config,
        session: &'a Session,
        current: Option<&'a Thread>,
        earlier: bool,
        since: u64,
    ) -> Message<'a> {
        let body = self.body();
        let turn = current.and_then(|t| t.turn.as_ref());
        let (project, configured_project) = config.project_label(&self.cwd);
        Message {
            id: &self.id,
            earlier,
            previous: self.previous.as_deref(),
            session: &self.key,
            unread: session.unread.as_deref(),
            project,
            configured_project,
            title: &session.title,
            model: current.and_then(|t| t.session.settings.model.as_deref()),
            effort: current.and_then(|t| t.session.settings.effort.as_deref()),
            progress: turn
                .filter(|t| t.busy)
                .and_then(|t| t.progress.last())
                .map(String::as_str),
            progress_count: turn.map_or(self.progress_count, Turn::progress_count),
            duration_ms: self.duration_ms,
            text: &body.text,
            quote: &body.quote,
            file: &self.file,
            upload_extension: Path::new(&self.upload)
                .extension()
                .and_then(|ext| ext.to_str()),
            state: if current.is_some_and(Thread::needs_sync) {
                State::Reconnecting
            } else {
                self.state
            },
            error: &self.error,
            images: body
                .images
                .iter()
                .map(|i| if i.generated { "generated" } else { "upload" })
                .collect(),
            steers: &body.steers,
            turn: turn.map(|r| r.id.as_str()),
            approval: turn.and_then(|r| r.approvals.front()).map(|a| Approval {
                id: &a.id,
                text: &a.text,
            }),
            recovery: current.and_then(|t| t.recovery.as_ref()),
            codex: self.key.starts_with("codex"),
            can_stop: turn.is_some_and(Turn::can_stop),
            parent: &self.parent,
            created: self.created,
            completed: self.completed,
            deferred: self.body.is_none(),
            answer: (since == 0 || self.answered > since || body.answer.is_empty())
                .then_some(&body.answer),
        }
    }
}

impl Host {
    pub fn message_response(&self, row: &Row) -> Result<Response> {
        let store = self.store.lock();
        let thread = store
            .threads
            .get(&row.key)
            .context("Conversation unavailable.")?;
        Ok(Json(row.view(&self.config, &thread.session, None, false, 0)).into_response())
    }
}
