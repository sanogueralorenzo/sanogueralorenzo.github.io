mod api;
mod queue;
mod session;
mod worktree;

use crate::{
    agent::{
        self, Command,
        errors::HookError,
        process::{self, Cancel},
        reply::quote_reply,
    },
    git,
    server::{ApiResult, fail},
};
use axum::http::StatusCode;
use queue::{Batch, Queue};
use rusqlite::Connection;
use serde::Deserialize;
use serde_json::{Value, json};
use std::{
    collections::{BTreeMap, HashMap, VecDeque},
    env, fs,
    path::{Path, PathBuf},
    sync::{Arc, Mutex},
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

#[derive(Clone, Copy, Deserialize, PartialEq)]
#[serde(rename_all = "snake_case")]
enum Kind {
    Timeline,
    Inline,
    Review,
}

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Event {
    repo: String,
    pull: u64,
    kind: Kind,
    id: Option<u64>,
    text: Option<String>,
    since: Option<String>,
}

impl Event {
    fn pull_key(&self) -> PullKey {
        (self.repo.clone(), self.pull)
    }

    fn pull_endpoint(&self) -> String {
        format!("repos/{}/pulls/{}", self.repo, self.pull)
    }

    fn thread(&self, comment: &api::Comment) -> u64 {
        if self.timeline() || comment.summary {
            0
        } else {
            comment.in_reply_to_id.unwrap_or(comment.id)
        }
    }

    fn timeline(&self) -> bool {
        self.kind == Kind::Timeline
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

    fn matches(&self, comment: &api::Comment, viewer: &str) -> bool {
        if comment
            .user
            .as_ref()
            .is_none_or(|user| user.login != viewer)
        {
            return false;
        }
        if self.kind == Kind::Review {
            return true;
        }
        self.id.map_or_else(
            || comment.created_at.as_str() >= self.since.as_deref().unwrap(),
            |id| comment.id == id,
        ) && comment.body.as_deref().is_some_and(|body| {
            body.trim_end()
                .lines()
                .eq(self.text.as_deref().unwrap().trim_end().lines())
        })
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
    pub fn new(home: &Path, commands: agent::Commands) -> Result<Option<Self>, String> {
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
                seen: Mutex::new(VecDeque::new()),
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
        if event.pull == 0 || event.id == Some(0) {
            return Err(fail("Invalid GitHub ID"));
        }
        event.repo.make_ascii_lowercase();
        if !self.runner.repos.contains_key(&event.repo) {
            return Ok(json!({"accepted":false}));
        }
        if event.kind == Kind::Review {
            if event.id.is_none() || event.text.is_some() || event.since.is_some() {
                return Err(fail("Invalid GitHub review event"));
            }
        } else {
            let text = event
                .text
                .as_deref()
                .ok_or(fail("Missing GitHub comment text"))?;
            if agent::route(&self.runner.commands, text).is_err() {
                return Ok(json!({"accepted":false}));
            }
            if !event.since.as_deref().is_some_and(valid_since) {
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

fn valid_since(value: &str) -> bool {
    value.len() == 20
        && value
            .bytes()
            .zip(b"0000-00-00T00:00:00Z")
            .all(|(actual, expected)| {
                if *expected == b'0' {
                    actual.is_ascii_digit()
                } else {
                    actual == *expected
                }
            })
}

type PullKey = (String, u64);
type Seen = (PullKey, bool, i64);

struct Runner {
    worktrees: PathBuf,
    commands: agent::Commands,
    repos: BTreeMap<String, PathBuf>,
    db: Mutex<Connection>,
    cancel: Cancel,
    queue: Mutex<Queue>,
    seen: Mutex<VecDeque<Seen>>,
    idle: Notify,
}

impl Runner {
    async fn prepare(&self, event: &Event, batch: &mut Batch) -> Result<Vec<api::Comment>, String> {
        let viewer: api::User = api::get("user").await?;
        let mut summary = None;
        let is_review = event.kind == Kind::Review;
        let endpoint = if is_review {
            let id = event.id.unwrap();
            let url = format!("{}/reviews/{id}", event.pull_endpoint());
            let review: api::Review = api::get(&url).await?;
            if !review.published_by(&viewer.login) {
                return Ok(Vec::new());
            }
            summary = review.summary(event, id);
            format!("{url}/comments")
        } else {
            format!(
                "{}?since={}",
                event.comment_endpoint(),
                event.since.as_deref().unwrap()
            )
        };
        for delay in [0, 2, 4] {
            if delay > 0 {
                tokio::time::sleep(Duration::from_secs(delay)).await;
            }
            let mut history = api::comments(&endpoint).await?;
            history.sort_unstable_by_key(|comment| comment.id);
            history.retain(|comment| event.matches(comment, &viewer.login));
            if history.is_empty() && !is_review {
                continue;
            }
            history.extend(summary);
            let mut seen = self.seen.lock().unwrap();
            for comment in &history {
                let key = (event.pull_key(), event.timeline(), comment.request_id()?);
                if seen.contains(&key) || !batch.accept(self, event, comment)? {
                    continue;
                }
                seen.push_back(key);
                if seen.len() > 2048 {
                    seen.pop_front();
                }
                if !is_review {
                    break;
                }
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
        comments: Vec<api::Comment>,
        batch: &mut Batch,
    ) -> Result<(), String> {
        if batch.requests.is_empty() {
            return Ok(());
        }

        let history = if batch.requests.keys().any(|id| *id > 0) {
            api::comments(&event.comment_endpoint()).await?
        } else {
            Vec::new()
        };
        let mut error = None;
        for comment in &comments {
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
            let job = Request {
                event,
                pull: &pull,
                worktree: &worktree,
                comment,
                history: context,
                request: &pending.request,
            };
            for (keyword, key) in pending.agents {
                if let Err(message) = self
                    .reply(&job, &keyword, &self.commands[&keyword], &key)
                    .await
                {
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
        key: &str,
    ) -> Result<(), String> {
        let comment = job.comment;
        let event = job.event;
        let root = event.thread(comment);
        let (previous, known) = {
            let db = self.db.lock().unwrap();
            (
                session::load(&db, key).map_err(|_| "Cannot read GitHub session")?,
                session::comments(&db, key, root)
                    .map_err(|_| "Cannot read GitHub comment history")?,
            )
        };
        let last_thread = previous.as_ref().and_then(|session| session.last_thread);
        let context = job.new_comments(&known, root);
        let prompt = job.prompt(last_thread, &context, root);
        let result = process::execute(
            "GitHub",
            command,
            &job.worktree.prompt(prompt),
            &job.worktree.directory,
            previous.as_ref().map(|session| session.id.as_str()),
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
            .and_then(|reply| reply.author.as_deref())
            .unwrap_or(keyword)
            .replace(
                |ch: char| !ch.is_ascii_alphanumeric() && !"-_".contains(ch),
                "",
            );
        let mut header = format!("**{label}**");
        if root == 0 {
            header.push_str(&format!(" · [Request]({})", comment.html_url));
        }
        let mut body = match &result {
            Ok(reply) => quote_reply(&header, &reply.answer),
            Err(error) => format!(
                "{header}\n\n⚠️ {}",
                error.public()["message"]
                    .as_str()
                    .unwrap_or("Command failed")
            ),
        };
        job.worktree.warn(&mut body);
        if let Ok(reply) = &result {
            session::complete(
                &mut self.db.lock().unwrap(),
                key,
                &reply.session,
                root,
                comment.request_id()?,
                context.iter().map(|comment| comment.id),
            )
            .map_err(|_| "Cannot save GitHub session")?;
        }
        let sent = api::post(&destination, json!({"body":body}))
            .await
            .map_err(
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
    worktree: &'a git::Worktree,
    comment: &'a api::Comment,
    history: &'a [api::Comment],
    request: &'a str,
}

impl Request<'_> {
    fn new_comments(&self, known: &HashMap<u64, bool>, root: u64) -> Vec<&api::Comment> {
        let mut unseen: Vec<_> = self
            .history
            .iter()
            .filter(|comment| {
                comment.precedes(self.comment)
                    && !known.contains_key(&comment.id)
                    && (root == 0 || comment.in_reply_to_id.unwrap_or(comment.id) == root)
            })
            .collect();
        unseen.sort_by_key(|comment| comment.id);
        unseen
    }

    fn prompt(&self, last_thread: Option<u64>, unseen: &[&api::Comment], root: u64) -> String {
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
        let messages = unseen[unseen.len().saturating_sub(20)..]
            .iter()
            .map(|comment| {
                let author = comment
                    .user
                    .as_ref()
                    .map_or("unknown", |user| user.login.as_str());
                (
                    author,
                    limit(comment.body.as_deref().unwrap_or(""), 2000).into(),
                )
            });
        agent::format_prompt(prompt, "\nEarlier comments:", messages, self.request)
    }
}

fn limit(text: &str, chars: usize) -> &str {
    text.char_indices()
        .nth(chars)
        .map_or(text, |(end, _)| &text[..end])
}
