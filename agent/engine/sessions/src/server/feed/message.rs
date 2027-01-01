use super::projects::project_label;
use crate::server::Host;
use agent_engine::{Config, Exchange, Recovery, Session, State, Thread, Turn};
use anyhow::{Context, Result};
use axum::{
    Json,
    response::{IntoResponse, Response},
};
use serde::Serialize;

#[derive(Serialize)]
struct Attachment<'a> {
    name: &'a str,
    extension: Option<&'a str>,
}

#[derive(Serialize)]
pub(super) struct Progress<'a> {
    id: &'a str,
    text: Option<&'a String>,
    count: usize,
}

impl<'a> Progress<'a> {
    pub(super) fn since(row: &'a Exchange, thread: &'a Thread, since: u64) -> Option<Self> {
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
pub(super) struct Approval<'a> {
    id: &'a str,
    text: &'a str,
}

impl<'a> Approval<'a> {
    pub(super) fn pending(turn: Option<&'a Turn>) -> Option<Self> {
        let approval = turn?.approvals.front()?;
        Some(Self {
            id: &approval.id,
            text: &approval.text,
        })
    }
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
    files: Vec<Attachment<'a>>,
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

impl<'a> Message<'a> {
    pub(super) fn new(
        row: &'a Exchange,
        config: &'a Config,
        session: &'a Session,
        current: Option<&'a Thread>,
        earlier: bool,
        since: u64,
    ) -> Message<'a> {
        let body = row.body();
        let turn = current.and_then(|t| t.turn.as_ref());
        let (project, configured_project) = project_label(config, &row.cwd);
        Message {
            id: &row.id,
            earlier,
            previous: row.previous.as_deref(),
            session: &row.key,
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
            progress_count: turn
                .filter(|t| t.busy)
                .map_or(row.progress_count, Turn::progress_count),
            duration_ms: row.duration_ms,
            text: &body.text,
            quote: &body.quote,
            files: row
                .files
                .iter()
                .enumerate()
                .map(|(index, name)| Attachment {
                    name,
                    extension: row
                        .uploads
                        .get(index)
                        .filter(|_| row.active())
                        .and_then(|p| p.extension()?.to_str()),
                })
                .collect(),
            state: row.status(current),
            error: &row.error,
            images: body
                .images
                .iter()
                .map(|i| if i.generated { "generated" } else { "upload" })
                .collect(),
            steers: &body.steers,
            turn: turn.map(|r| r.id.as_str()),
            approval: Approval::pending(turn),
            recovery: current.and_then(|t| t.recovery.as_ref()),
            codex: row.key.starts_with("codex"),
            can_stop: turn.is_some_and(Turn::can_stop),
            parent: &row.parent,
            created: row.created,
            completed: row.completed,
            deferred: !row.loaded(),
            answer: (since == 0 || row.answered > since || body.answer.is_empty())
                .then_some(&body.answer),
        }
    }
}

impl Host {
    pub fn message_response(&self, row: &Exchange) -> Result<Response> {
        self.engine.read(|store| {
            let thread = store
                .thread(&row.key)
                .context("Conversation unavailable.")?;
            Ok(Json(Message::new(
                row,
                &self.engine.config,
                &thread.session,
                None,
                false,
                0,
            ))
            .into_response())
        })
    }
}
