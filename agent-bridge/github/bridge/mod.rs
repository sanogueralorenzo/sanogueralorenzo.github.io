mod api;
mod session;
mod worktree;

use crate::{
    agent::{
        self, Command, Commands,
        errors::HookError,
        process::{self, Cancel},
        reply::quote_reply,
    },
    server::{ApiResult, fail},
};
use axum::http::StatusCode;
use regex::Regex;
use rusqlite::Connection;
use serde::Deserialize;
use serde_json::{Value, json};
use std::{
    collections::{BTreeMap, HashMap, VecDeque, hash_map::Entry},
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

    fn comment_endpoint(&self) -> String {
        if matches!(self.kind, Kind::Timeline(_)) {
            format!("repos/{}/issues/{}/comments", self.repo, self.pull)
        } else {
            format!("{}/comments", self.pull_endpoint())
        }
    }

    async fn comments(&self) -> Result<Vec<api::Comment>, String> {
        let viewer: api::User = api::get("user").await?;
        let mine = |comment: &api::Comment| {
            comment
                .user
                .as_ref()
                .is_some_and(|user| user.login == viewer.login)
        };
        let mut comments = match &self.kind {
            Kind::Review { id } => {
                let review_url = format!("{}/reviews/{id}", self.pull_endpoint());
                let review: api::Review = api::get(&review_url).await?;
                if review.submitted_at.is_none()
                    || review.state == "PENDING"
                    || review.user.login != viewer.login
                {
                    return Ok(Vec::new());
                }
                let mut comments = api::comments(&format!("{review_url}/comments")).await?;
                comments.retain(mine);
                comments
            }
            Kind::Timeline(post) | Kind::Inline(post) => {
                let mut comments =
                    api::comments(&format!("{}?since={}", self.comment_endpoint(), post.since))
                        .await?;
                comments
                    .retain(|comment| mine(comment) && comment.body.as_ref() == Some(&post.text));
                if let Some(id) = post.id
                    && comments.iter().any(|comment| comment.id == id.get())
                {
                    comments.retain(|comment| comment.id == id.get());
                } else {
                    comments.retain(|comment| comment.created_at >= post.since);
                }
                comments
            }
        };
        comments.sort_by_key(|comment| comment.id);
        Ok(comments)
    }
}

#[derive(Default)]
struct Queue {
    pulls: HashMap<PullKey, VecDeque<Event>>,
    pending: usize,
    replies: u64,
    error: Option<String>,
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
            let checkout = path
                .canonicalize()
                .map_err(|_| "Configured GitHub checkout is missing")?;
            if !path.is_absolute() || !checkout.is_dir() || !checkout.join(".git").exists() {
                return Err(
                    "Configured GitHub checkout must be an absolute Git checkout path".into(),
                );
            }
            if repos.insert(repo.to_ascii_lowercase(), checkout).is_some() {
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
        queue.pending += 1;
        let key = event.pull_key();
        match queue.pulls.entry(key.clone()) {
            Entry::Occupied(mut pull) => pull.get_mut().push_back(event),
            Entry::Vacant(pull) => {
                pull.insert(VecDeque::from([event]));
                tokio::spawn(self.runner.clone().drain(key));
            }
        }
        Ok(json!({"accepted":true}))
    }

    pub async fn close(&self) {
        self.runner.cancel.send_replace(true);
        loop {
            let idle = self.runner.idle.notified();
            if self.runner.queue.lock().unwrap().pulls.is_empty() {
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
    async fn drain(self: Arc<Self>, key: PullKey) {
        loop {
            let event = {
                let mut queue = self.queue.lock().unwrap();
                let Some(event) = queue.pulls.get_mut(&key).unwrap().pop_front() else {
                    queue.pulls.remove(&key);
                    self.idle.notify_one();
                    return;
                };
                event
            };
            let outcome = tokio::select! {
                biased;
                _ = process::cancelled(&self.cancel) => Err("GitHub queue stopped".into()),
                result = self.process(event) => result,
            };
            let mut queue = self.queue.lock().unwrap();
            queue.pending -= 1;
            queue.error = outcome.err();
        }
    }

    async fn process(&self, event: Event) -> Result<(), String> {
        let comments = event.comments().await?;
        let mut prepared = None;
        let mut error = None;
        for comment in &comments {
            let Ok((routes, request)) =
                agent::route(&self.commands, comment.body.as_deref().unwrap_or_default())
            else {
                continue;
            };
            let root = if matches!(event.kind, Kind::Timeline(_)) {
                0
            } else {
                comment.in_reply_to_id.unwrap_or(comment.id)
            };
            for (keyword, command) in routes {
                let key = json!([event.repo, event.pull, command]).to_string();
                let known = session::comments(&self.db.lock().unwrap(), &key, root)
                    .map_err(|_| "Cannot read GitHub comment history")?;
                if known.get(&comment.id) == Some(&true) {
                    continue;
                }
                let (pull, worktree, history) = match &prepared {
                    Some(data) => data,
                    None => prepared.insert(self.prepare(&event).await?),
                };
                let job = Request {
                    event: &event,
                    pull,
                    worktree,
                    comment,
                    history,
                    request,
                    root,
                    key,
                    known,
                };
                if let Err(message) = self.reply(&job, &keyword, command).await {
                    error = Some(message);
                }
            }
            if !matches!(event.kind, Kind::Review { .. }) && prepared.is_some() {
                break;
            }
        }
        error.map_or(Ok(()), Err)
    }

    async fn prepare(
        &self,
        event: &Event,
    ) -> Result<(api::Pull, PathBuf, Vec<api::Comment>), String> {
        let pull: api::Pull = api::get(&event.pull_endpoint()).await?;
        let worktree = worktree::prepare(
            &self.worktrees,
            &event.repo,
            &self.repos[&event.repo],
            event.pull.get(),
            &pull.head.sha,
        )
        .await?;
        let history = api::comments(&event.comment_endpoint()).await?;
        Ok((pull, worktree, history))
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
        let previous = session::load(&self.db.lock().unwrap(), key)
            .map_err(|_| "Cannot read GitHub session")?;
        let last_thread = previous.as_ref().and_then(|session| session.last_thread);
        let context = job.new_comments();
        let prompt = job.prompt(last_thread, &context);
        let result = process::execute(
            command,
            &prompt,
            job.worktree,
            previous.as_ref().map(|session| session.id.as_str()),
            &self.cancel,
            |id| {
                session::checkpoint(&self.db.lock().unwrap(), key, id)
                    .map_err(|_| HookError::new("command_failed"))
            },
        )
        .await;

        let destination = if root == 0 {
            event.comment_endpoint()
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
            Err(error) => format!(
                "**{label}**\n\n⚠️ {}",
                error.public()["message"]
                    .as_str()
                    .unwrap_or("Command failed")
            ),
        };
        if root == 0 {
            body.push_str(&format!(
                "\n\n[In reply to your request]({})",
                comment.html_url
            ));
        }
        if let Ok(reply) = &result {
            session::complete(
                &mut self.db.lock().unwrap(),
                key,
                &reply.session,
                root,
                comment.id,
                context.iter().map(|comment| comment.id),
            )
            .map_err(|_| "Cannot save GitHub session")?;
        }
        let sent = api::post(&destination, &body).await.map_err(
            |_| "GitHub reply could not be confirmed. Check the thread before retrying.",
        )?;
        self.queue.lock().unwrap().replies += 1;
        if result.is_ok() {
            session::remember(&self.db.lock().unwrap(), key, root, sent)
                .map_err(|_| "Cannot save GitHub reply")?;
        }
        result
            .map(|_| ())
            .map_err(|_| format!("{label} returned an error on GitHub"))
    }
}

struct Request<'a> {
    event: &'a Event,
    pull: &'a api::Pull,
    worktree: &'a Path,
    comment: &'a api::Comment,
    history: &'a [api::Comment],
    request: &'a str,
    root: u64,
    key: String,
    known: HashMap<u64, bool>,
}

impl Request<'_> {
    fn new_comments(&self) -> Vec<&api::Comment> {
        let root = self.root;
        let mut unseen: Vec<_> = self
            .history
            .iter()
            .filter(|comment| {
                comment.id < self.comment.id
                    && !self.known.contains_key(&comment.id)
                    && (root == 0 || comment.in_reply_to_id.unwrap_or(comment.id) == root)
            })
            .collect();
        unseen.sort_by_key(|comment| comment.id);
        unseen
    }

    fn prompt(&self, last_thread: Option<u64>, unseen: &[&api::Comment]) -> String {
        let root = self.root;
        let mut prompt = String::new();
        if last_thread.is_none() {
            prompt.push_str("You’re replying to a GitHub pull request comment. Answer the latest request in concise GitHub Markdown. Use the PR, diff, and earlier comments as context.\n\n");
            prompt.push_str(&format!(
                "Pull request: {}#{} — {}\nPR head: {} ({})\n",
                self.event.repo,
                self.event.pull,
                self.pull.title,
                self.pull.head.sha,
                self.pull.head.branch
            ));
            if let Some(body) = &self.pull.body {
                prompt.push_str(&format!("\nPR description:\n{}\n", limit(body, 4000)));
            }
        }
        if root != 0 && last_thread != Some(root) {
            let anchor = self.history.iter().find(|comment| comment.id == root);
            let path = self.comment.path.as_ref().or_else(|| anchor?.path.as_ref());
            let line = self
                .comment
                .line
                .or(self.comment.original_line)
                .or_else(|| {
                    let anchor = anchor?;
                    anchor.line.or(anchor.original_line)
                });
            let diff = self
                .comment
                .diff_hunk
                .as_ref()
                .or_else(|| anchor?.diff_hunk.as_ref());
            if let Some(path) = path {
                prompt.push_str(&format!("Location: {path}"));
                if let Some(line) = line {
                    prompt.push_str(&format!(", line {line}"));
                }
                prompt.push('\n');
            }
            if let Some(diff) = diff {
                prompt.push_str(&format!("\nDiff:\n{}\n", limit(diff, 8000)));
            }
        }
        if !unseen.is_empty() {
            prompt.push_str("\nEarlier comments:\n");
            for comment in &unseen[unseen.len().saturating_sub(20)..] {
                let author = comment
                    .user
                    .as_ref()
                    .map_or("unknown", |user| user.login.as_str());
                let text = limit(comment.body.as_deref().unwrap_or(""), 2000).replace('\n', "\n> ");
                prompt.push_str(&format!("> {author}: {text}\n"));
            }
        }
        if prompt.is_empty() {
            self.request.into()
        } else {
            format!("{prompt}\nRequest:\n{}", self.request)
        }
    }
}

fn limit(text: &str, chars: usize) -> &str {
    text.char_indices()
        .nth(chars)
        .map_or(text, |(end, _)| &text[..end])
}
