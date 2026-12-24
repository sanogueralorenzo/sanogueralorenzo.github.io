mod api;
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
    server::{ApiResult, fail},
};
use axum::http::StatusCode;
use queue::{Batch, Queue};
use regex::Regex;
use rusqlite::Connection;
use serde::Deserialize;
use serde_json::{Value, json};
use std::{
    collections::BTreeMap,
    env, fs,
    num::NonZeroU64,
    path::{Path, PathBuf},
    sync::{Arc, LazyLock, Mutex},
    time::Duration,
};
use tokio::{
    sync::{Notify, watch},
    time::timeout,
};

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
pub struct Config {
    repos: BTreeMap<String, PathBuf>,
}

#[derive(Deserialize)]
struct Event {
    repo: String,
    pull: NonZeroU64,
    #[serde(flatten)]
    kind: Kind,
}

#[derive(Deserialize)]
#[serde(tag = "kind", rename_all = "snake_case", deny_unknown_fields)]
enum Kind {
    Timeline(Comment),
    Inline(Comment),
    Review { id: NonZeroU64 },
}

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Comment {
    id: Option<NonZeroU64>,
    text: String,
    since: String,
}

impl Event {
    fn pull_key(&self) -> PullKey {
        (self.repo.clone(), self.pull)
    }

    fn pull_endpoint(&self) -> String {
        format!("repos/{}/pulls/{}", self.repo, self.pull)
    }

    fn timeline(&self) -> bool {
        matches!(self.kind, Kind::Timeline(_))
    }

    fn timeline_endpoint(&self) -> String {
        format!("repos/{}/issues/{}/comments", self.repo, self.pull)
    }

    fn comment_endpoint(&self) -> String {
        if self.timeline() {
            self.timeline_endpoint()
        } else {
            format!("{}/comments", self.pull_endpoint())
        }
    }

    fn thread(&self, comment: &api::Comment) -> u64 {
        if self.timeline() || comment.summary {
            0
        } else {
            comment.in_reply_to_id.unwrap_or(comment.id)
        }
    }

    fn matches(&self, comment: &api::Comment, viewer: &str) -> bool {
        if comment
            .user
            .as_ref()
            .is_none_or(|user| user.login != viewer)
        {
            return false;
        }
        match &self.kind {
            Kind::Review { id } => comment.pull_request_review_id == Some(id.get()),
            Kind::Timeline(post) | Kind::Inline(post) => {
                comment.updated_at > post.since
                    && post.id.map_or_else(
                        || comment.created_at >= post.since,
                        |id| comment.id == id.get(),
                    )
                    && comment.body.as_deref().is_some_and(|body| {
                        body.trim_end().lines().eq(post.text.trim_end().lines())
                    })
            }
        }
    }
}

pub struct Github {
    runner: Arc<Runner>,
}

impl Config {
    pub fn load(home: &Path) -> Result<Option<Self>, String> {
        let folder = home.join("integrations/github");
        let source = match fs::read(folder.join("config.json")) {
            Ok(source) => source,
            Err(error) if error.kind() == std::io::ErrorKind::NotFound => return Ok(None),
            Err(_) => return Err("Cannot read GitHub configuration".into()),
        };
        let config: Config =
            serde_json::from_slice(&source).map_err(|_| "Invalid GitHub configuration")?;
        if config.repos.is_empty() {
            return Ok(None);
        }
        let local_home = PathBuf::from(env::var_os("HOME").ok_or("HOME is missing")?);
        let mut repos = BTreeMap::new();
        for (repo, path) in config.repos {
            let valid_part = |part: &str| {
                !part.is_empty()
                    && !matches!(part, "." | "..")
                    && part
                        .bytes()
                        .all(|b| b.is_ascii_alphanumeric() || b"-_.".contains(&b))
            };
            if !repo
                .split_once('/')
                .is_some_and(|(owner, name)| valid_part(owner) && valid_part(name))
                || repo.len() > 140
            {
                return Err("GitHub repository keys must use owner/repo".into());
            }
            let path = path
                .strip_prefix("~")
                .map(|rest| local_home.join(rest))
                .unwrap_or(path);
            let workspace = path
                .canonicalize()
                .map_err(|_| "Configured GitHub directory is missing")?;
            if !path.is_absolute()
                || !workspace.is_dir()
                || git::checkout_paths(&workspace).is_none()
            {
                return Err("Configure an absolute directory within a Git checkout".into());
            }
            if repos.insert(repo.to_ascii_lowercase(), workspace).is_some() {
                return Err("Duplicate GitHub repository".into());
            }
        }
        Ok(Some(Self { repos }))
    }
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
            }),
        }))
    }

    pub async fn login_ready(&self) -> bool {
        matches!(
            timeout(Duration::from_secs(4), api::get::<api::User>("user")).await,
            Ok(Ok(user)) if !user.login.is_empty()
        )
    }

    pub fn health(&self) -> Value {
        let queue = self.runner.queue.lock().unwrap();
        json!({"pending":queue.pending,"replies":queue.replies,"error":queue.error})
    }

    pub fn submit(&self, value: Value) -> ApiResult<Value> {
        let mut event: Event =
            serde_json::from_value(value).map_err(|_| fail("Invalid GitHub event"))?;
        event.repo.make_ascii_lowercase();
        if !self.runner.repos.contains_key(&event.repo) {
            return Ok(json!({"accepted":false}));
        }
        if let Kind::Timeline(comment) | Kind::Inline(comment) = &event.kind {
            if agent::route(&self.runner.commands, &comment.text).is_err() {
                return Ok(json!({"accepted":false}));
            }
            static SINCE: LazyLock<Regex> = LazyLock::new(|| {
                Regex::new(r"\A[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z\z").unwrap()
            });
            if !SINCE.is_match(&comment.since) {
                return Err(fail("Invalid GitHub event time"));
            }
        }
        let mut queue = self.runner.queue.lock().unwrap();
        if *self.runner.cancel.borrow() || queue.pending >= 100 {
            return Err((StatusCode::SERVICE_UNAVAILABLE, "GitHub queue unavailable"));
        }
        queue.submit(self.runner.clone(), event);
        Ok(json!({"accepted":true}))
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

type PullKey = (String, NonZeroU64);

struct Runner {
    worktrees: PathBuf,
    commands: Commands,
    repos: BTreeMap<String, PathBuf>,
    db: Mutex<Connection>,
    cancel: Cancel,
    queue: Mutex<Queue>,
    idle: Notify,
}

impl Runner {
    async fn prepare(&self, event: &Event, batch: &mut Batch) -> Result<Vec<api::Comment>, String> {
        let viewer: api::User = api::get("user").await?;
        let endpoint = event.comment_endpoint();
        let mut summary = None;
        let is_review = matches!(event.kind, Kind::Review { .. });
        if let Kind::Review { id } = &event.kind {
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
            history.sort_unstable_by_key(|comment| comment.id);
            let mut requests = history
                .iter()
                .filter(|comment| event.matches(comment, &viewer.login))
                .peekable();
            if !is_review && requests.peek().is_none() {
                continue;
            }
            for comment in requests {
                if batch.accept(self, event, comment)? && !is_review {
                    break;
                }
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
        if batch.requests.is_empty() {
            return Ok(());
        }
        let mut error = None;
        for comment in &history {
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
            &job.worktree.prompt(prompt),
            &job.worktree.directory,
            previous.id.as_deref(),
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
        let label = result
            .as_ref()
            .ok()
            .and_then(|reply| reply.author())
            .unwrap_or(keyword)
            .replace(
                |ch: char| !ch.is_ascii_alphanumeric() && !"-_".contains(ch),
                "",
            );
        let mut body = match &result {
            Ok(reply) => {
                let header = reply.native_session().map_or_else(
                    || format!("**{label}**"),
                    |id| {
                        format!(
                            "[{label} ↗](#agent-bridge-session-{}-{id})",
                            label.to_ascii_lowercase()
                        )
                    },
                );
                quote_reply(&header, &reply.answer)
            }
            Err(error) => format!("**{label}**\n\n⚠️ {}", error.message),
        };
        if let Some(warning) = &job.worktree.warning {
            body.insert_str(0, &format!("{warning}\n\n"));
        }
        if root == 0 {
            body.push_str(&format!(
                "\n\n[In reply to your request]({})",
                comment.html_url
            ));
        }
        if result.is_ok() {
            session::complete(
                &mut self.db.lock().unwrap(),
                key,
                root,
                comment.request_id()?,
                &context,
            )
            .map_err(|_| "Cannot record GitHub request")?;
        }
        let sent = api::post(&destination, json!({"body":body}))
            .await
            .map_err(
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
    worktree: &'a worktree::Worktree,
    comment: &'a api::Comment,
    history: &'a [api::Comment],
    request: &'a str,
    root: u64,
    key: String,
}
