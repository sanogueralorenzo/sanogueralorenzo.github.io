mod api;
mod config;
mod event;
mod prompt;
mod queue;
mod session;
mod worktree;

use crate::{
    agent::{
        self, Command, Commands,
        errors::HookError,
        process::{self, Cancel},
        reply::quote_reply,
    },
    git,
    server::{ApiResult, decode, fail},
};
use axum::http::StatusCode;
pub use config::Config;
use event::{Event, Kind, PullKey};
use queue::{Batch, Queue};
use regex::Regex;
use rusqlite::Connection;
use serde::Serialize;
use std::{
    collections::{BTreeMap, HashSet},
    path::{Path, PathBuf},
    sync::{Arc, LazyLock, Mutex},
    time::Duration,
};
use tokio::{
    sync::{Notify, Semaphore, watch},
    time::timeout,
};

#[derive(Serialize)]
pub struct Health {
    pending: usize,
    replies: u64,
    error: Option<String>,
}

pub struct Github {
    runner: Arc<Runner>,
}

impl Github {
    pub fn new(home: &Path, commands: Commands) -> Result<Option<Self>, String> {
        let Some(Config { repos }) = Config::load(home)? else {
            return Ok(None);
        };
        let folder = home.join("integrations/github");
        let db = session::open(&folder.join("sessions.sqlite3"))?;
        let (cancel, _) = watch::channel(false);
        Ok(Some(Self {
            runner: Arc::new(Runner {
                worktrees: home.join("worktrees/github"),
                commands,
                repos,
                db: Mutex::new(db),
                cancel,
                queue: Mutex::new(Queue::default()),
                idle: Notify::new(),
                limit: Semaphore::new(8),
            }),
        }))
    }

    pub async fn login_ready(&self) -> bool {
        matches!(
            timeout(Duration::from_secs(4), api::get::<api::User>("user")).await,
            Ok(Ok(user)) if !user.login.is_empty()
        )
    }

    pub fn health(&self) -> Health {
        let queue = self.runner.queue.lock().unwrap();
        Health {
            pending: queue.pending,
            replies: queue.replies,
            error: queue.error.clone(),
        }
    }

    pub fn submit(&self, body: &[u8]) -> ApiResult<bool> {
        let mut event: Event = decode(body)?;
        event.repo.make_ascii_lowercase();
        if !self.runner.repos.contains_key(&event.repo) {
            return Ok(false);
        }
        if let Kind::Timeline(comment) | Kind::Inline(comment) = &event.kind {
            if agent::route(&self.runner.commands, &comment.text).is_err() {
                return Ok(false);
            }
            static SINCE: LazyLock<Regex> = LazyLock::new(|| {
                Regex::new(r"\A[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z\z").unwrap()
            });
            if !SINCE.is_match(&comment.since) {
                return Err(fail("Invalid GitHub event time"));
            }
        }
        let mut queue = self.runner.queue.lock().unwrap();
        if queue.contains(&event) {
            return Ok(true);
        }
        if *self.runner.cancel.borrow() || queue.pending >= 100 {
            return Err((StatusCode::SERVICE_UNAVAILABLE, "GitHub queue unavailable"));
        }
        queue.submit(self.runner.clone(), event);
        Ok(true)
    }

    pub async fn close(&self) {
        self.runner.cancel.send_replace(true);
        loop {
            let idle = self.runner.idle.notified();
            if self.runner.queue.lock().unwrap().pending == 0 {
                return;
            }
            idle.await;
        }
    }
}

struct Runner {
    worktrees: PathBuf,
    commands: Commands,
    repos: BTreeMap<String, PathBuf>,
    db: Mutex<Connection>,
    cancel: Cancel,
    queue: Mutex<Queue>,
    idle: Notify,
    limit: Semaphore,
}

impl Runner {
    async fn prepare(&self, event: &Event, batch: &mut Batch) -> Result<Vec<api::Comment>, String> {
        let viewer: api::User = api::get("user").await?;
        let endpoint = event.comment_endpoint();
        let mut summary = None;
        let is_review = matches!(event.kind, Kind::Review { .. });
        if let Kind::Review { id } = &event.kind {
            tokio::time::sleep(Duration::from_secs(2)).await;
            let review: api::Review =
                api::get(&format!("{}/reviews/{id}", event.pull_endpoint())).await?;
            if !review.published_by(&viewer.login) {
                return Ok(Vec::new());
            }
            summary = review.summary(event, id.get());
        }
        for delay in [0, 2, 4] {
            if delay > 0 {
                tokio::time::sleep(Duration::from_secs(delay)).await;
            }
            let mut history = api::comments(&endpoint).await?;
            let mut requests = history
                .iter()
                .filter(|comment| event.matches(comment, &viewer.login))
                .peekable();
            if !is_review && requests.peek().is_none() {
                continue;
            }
            let mut threads = HashSet::new();
            for comment in requests {
                if batch.accept(self, event, comment)? {
                    threads.insert(event.thread(comment));
                    if !is_review {
                        break;
                    }
                }
            }
            if !is_review && threads.is_empty() {
                return Ok(Vec::new());
            }
            if !event.timeline() {
                history.retain(|comment| threads.contains(&event.thread(comment)));
            }
            if let Some(comment) = summary
                && batch.accept(self, event, &comment)?
            {
                history.push(comment);
            }
            return Ok(history);
        }
        Err(format!(
            "Could not verify the published GitHub comment on {}#{}",
            event.repo, event.pull
        ))
    }

    async fn process(
        &self,
        event: &Event,
        history: Vec<api::Comment>,
        batch: &mut Batch,
    ) -> Result<(), String> {
        let mut error = None;
        for comment in &history {
            if batch.requests.is_empty() {
                break;
            }
            let Some(pending) = batch.requests.remove(&comment.request_id()?) else {
                continue;
            };
            let timeline;
            let context = if comment.summary {
                timeline = api::comments(&event.timeline_endpoint()).await?;
                &timeline
            } else {
                &history
            };
            let pull: api::Pull = api::get(&event.pull_endpoint()).await?;
            let title = pull
                .title
                .as_deref()
                .map(str::trim)
                .filter(|title| !title.is_empty())
                .map(|title| format!("PR: {title}"));
            let worktree = worktree::prepare(
                &self.worktrees,
                &self.repos[&event.repo],
                event,
                &pull.head.sha,
            )
            .await?;
            for (keyword, key) in pending.agents {
                let job = Request {
                    event,
                    title: title.as_deref(),
                    worktree: &worktree,
                    comment,
                    history: context,
                    request: &pending.request,
                    root: event.thread(comment),
                    key,
                };
                if let Err(message) = self.reply(&job, &keyword, &self.commands[&keyword]).await {
                    error = Some(message);
                }
            }
        }
        error.map_or(Ok(()), Err)
    }

    async fn reply(
        &self,
        job: &Request<'_>,
        keyword: &str,
        command: &Command,
    ) -> Result<(), String> {
        let comment = job.comment;
        let event = job.event;
        let root = job.root;
        let key = &job.key;
        let previous = session::load(&self.db.lock().unwrap(), key, root)
            .map_err(|_| "Cannot read GitHub session")?;
        let (prompt, context) = job.prompt(&previous);
        let result = process::execute(
            command,
            job.worktree.prompt(prompt),
            &job.worktree.directory,
            previous.id.as_deref(),
            job.title,
            &self.cancel,
            |id| {
                session::checkpoint(&self.db.lock().unwrap(), key, id)
                    .map_err(|_| HookError::new("command_failed"))
            },
        )
        .await;

        let destination = if root == 0 {
            event.timeline_endpoint()
        } else {
            format!("{}/comments/{root}/replies", event.pull_endpoint())
        };
        let reply = result.as_ref().ok();
        let label = reply
            .and_then(|reply| reply.author())
            .unwrap_or(keyword)
            .replace(
                |ch: char| !ch.is_ascii_alphanumeric() && !"-_".contains(ch),
                "",
            );
        let mut header = reply.and_then(|reply| reply.native_session()).map_or_else(
            || format!("**{label}**"),
            |id| {
                format!(
                    "[{label} ↗](#agent-bridge-session-{}-{id})",
                    label.to_ascii_lowercase()
                )
            },
        );
        if root == 0 {
            header.push_str(&format!(" · [Request]({})", comment.html_url));
        }
        let mut body = match &result {
            Ok(reply) => quote_reply(&header, &reply.answer),
            Err(error) => format!("{header}\n\n⚠️ {}", error.message),
        };
        job.worktree.warn(&mut body);
        if *self.cancel.borrow() {
            return Err("GitHub queue stopped".into());
        }
        session::record(
            &mut self.db.lock().unwrap(),
            key,
            root,
            comment.request_id()?,
            &context,
            reply.map(|r| r.session.as_str()),
        )
        .map_err(|_| "Cannot record GitHub request")?;
        let sent = api::post(&destination, &body).await.map_err(
            |_| "GitHub reply could not be confirmed. Check the thread before retrying.",
        )?;
        self.queue.lock().unwrap().replies += 1;
        session::remember(&self.db.lock().unwrap(), key, root, sent)
            .map_err(|_| "Cannot record GitHub reply")?;
        result
            .map(|_| ())
            .map_err(|_| format!("{label} returned an error on GitHub"))
    }
}

struct Request<'a> {
    event: &'a Event,
    title: Option<&'a str>,
    worktree: &'a git::Worktree,
    comment: &'a api::Comment,
    history: &'a [api::Comment],
    request: &'a str,
    root: u64,
    key: String,
}
