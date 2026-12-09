mod api;
mod session;
mod worktree;

use crate::{
    agent::{
        self, Command,
        errors::HookError,
        process::{self, Cancel},
        reply::quote_reply,
    },
    server::{ApiResult, fail},
};
use axum::http::StatusCode;
use rusqlite::Connection;
use serde::Deserialize;
use serde_json::{Value, json};
use std::{
    collections::{BTreeMap, HashSet, VecDeque},
    env, fs,
    path::{Path, PathBuf},
    sync::{Arc, Mutex},
    time::{Duration, Instant},
};
use tokio::{
    sync::{mpsc, watch},
    task::JoinHandle,
    time::timeout,
};

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Config {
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
    fn pull_endpoint(&self) -> String {
        format!("repos/{}/pulls/{}", self.repo, self.pull)
    }

    fn comment_endpoint(&self) -> String {
        if self.kind == Kind::Timeline {
            format!("repos/{}/issues/{}/comments", self.repo, self.pull)
        } else {
            format!("{}/comments", self.pull_endpoint())
        }
    }
}

#[derive(Default)]
struct Status {
    pending: usize,
    replies: u64,
    error: Option<String>,
}

pub struct Github {
    send: mpsc::Sender<Event>,
    status: Arc<Mutex<Status>>,
    cancel: Cancel,
    worker: Mutex<Option<JoinHandle<()>>>,
    repos: HashSet<String>,
    commands: Arc<BTreeMap<String, Command>>,
    login: tokio::sync::Mutex<Option<(Instant, bool)>>,
}

impl Github {
    pub fn new(
        home: &Path,
        definitions: &BTreeMap<String, Command>,
    ) -> Result<Option<Self>, String> {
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
        let db = Connection::open(folder.join("sessions.sqlite3"))
            .map_err(|_| "Cannot open GitHub sessions")?;
        db.execute_batch("CREATE TABLE IF NOT EXISTS sessions (
            scope TEXT PRIMARY KEY, session TEXT NOT NULL, after INTEGER NOT NULL, replies TEXT NOT NULL
        )").map_err(|_| "Cannot initialize GitHub sessions")?;
        let commands = Arc::new(definitions.clone());
        let status = Arc::new(Mutex::new(Status::default()));
        let (send, receive) = mpsc::channel(100);
        let (cancel, _) = watch::channel(false);
        let worker = Runner {
            worktrees: local_home.join(".codex/worktrees"),
            commands: commands.clone(),
            repos: repos.clone(),
            db: Mutex::new(db),
            cancel: cancel.clone(),
            status: status.clone(),
            seen: VecDeque::new(),
        };
        Ok(Some(Self {
            send,
            status,
            cancel,
            repos: repos.into_keys().collect(),
            commands,
            login: tokio::sync::Mutex::new(None),
            worker: Mutex::new(Some(tokio::spawn(worker.drain(receive)))),
        }))
    }

    pub async fn login_ready(&self) -> bool {
        let mut login = self.login.lock().await;
        if let Some((checked, ready)) = *login
            && checked.elapsed() < Duration::from_secs(60)
        {
            return ready;
        }
        let ready = timeout(Duration::from_secs(4), api::get::<api::User>("user"))
            .await
            .is_ok_and(|result| result.is_ok_and(|user| !user.login.is_empty()));
        *login = Some((Instant::now(), ready));
        ready
    }

    pub fn health(&self) -> Value {
        let status = self.status.lock().unwrap();
        json!({"pending":status.pending,"replies":status.replies,"error":status.error})
    }

    pub fn submit(&self, value: Value) -> ApiResult<Value> {
        let mut event: Event =
            serde_json::from_value(value).map_err(|_| fail("Invalid GitHub event"))?;
        if event.pull == 0 || event.id == Some(0) {
            return Err(fail("Invalid GitHub ID"));
        }
        event.repo.make_ascii_lowercase();
        if !self.repos.contains(&event.repo) {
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
            if agent::route(&self.commands, text).is_err() {
                return Ok(json!({"accepted":false}));
            }
            if !event.since.as_deref().is_some_and(valid_since) {
                return Err(fail("Invalid GitHub event time"));
            }
        }
        let mut status = self.status.lock().unwrap();
        self.send
            .try_send(event)
            .map_err(|_| (StatusCode::SERVICE_UNAVAILABLE, "GitHub queue unavailable"))?;
        status.pending += 1;
        Ok(json!({"accepted":true}))
    }

    pub async fn close(&self) {
        self.cancel.send_replace(true);
        let worker = self.worker.lock().unwrap().take();
        if let Some(worker) = worker {
            let _ = worker.await;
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

type Seen = (String, u64, bool, u64);

struct Runner {
    worktrees: PathBuf,
    commands: Arc<BTreeMap<String, Command>>,
    repos: BTreeMap<String, PathBuf>,
    db: Mutex<Connection>,
    cancel: Cancel,
    status: Arc<Mutex<Status>>,
    seen: VecDeque<Seen>,
}

impl Runner {
    async fn drain(mut self, mut receive: mpsc::Receiver<Event>) {
        let cancel = self.cancel.clone();
        loop {
            let event = tokio::select! {
                biased;
                _ = process::cancelled(&cancel) => return,
                event = receive.recv() => match event { Some(event) => event, None => return },
            };
            let outcome = tokio::select! {
                biased;
                _ = process::cancelled(&cancel) => return,
                result = self.process(event) => result,
            };
            let mut status = self.status.lock().unwrap();
            status.pending -= 1;
            status.error = outcome.err();
        }
    }

    async fn process(&mut self, event: Event) -> Result<(), String> {
        let viewer: api::User = api::get("user").await?;
        let endpoint = event.comment_endpoint();
        let target = event.pull_endpoint();
        let candidates = if event.kind == Kind::Review {
            let review_url = format!("{target}/reviews/{}", event.id.unwrap());
            let review: api::Review = api::get(&review_url).await?;
            if review.submitted_at.is_none()
                || review.state == "PENDING"
                || review.user.login != viewer.login
            {
                return Ok(());
            }
            api::comments(&format!("{review_url}/comments")).await?
        } else {
            api::comments(&format!(
                "{endpoint}?since={}",
                event.since.as_deref().unwrap()
            ))
            .await?
        };
        let mut comments: Vec<_> = candidates
            .into_iter()
            .filter(|comment| {
                comment
                    .user
                    .as_ref()
                    .is_some_and(|user| user.login == viewer.login)
                    && comment
                        .body
                        .as_deref()
                        .is_some_and(|body| agent::route(&self.commands, body).is_ok())
                    && (event.kind == Kind::Review || comment.body == event.text)
            })
            .collect();
        comments.sort_by_key(|comment| comment.id);
        let key = |id| {
            (
                event.repo.clone(),
                event.pull,
                event.kind == Kind::Timeline,
                id,
            )
        };
        if event.kind != Kind::Review {
            if let Some(id) = event.id
                && let Some(index) = comments.iter().position(|comment| comment.id == id)
            {
                comments = vec![comments.swap_remove(index)];
            } else {
                comments = comments
                    .into_iter()
                    .filter(|comment| {
                        comment.created_at.as_str() >= event.since.as_deref().unwrap()
                            && !self.seen.contains(&key(comment.id))
                    })
                    .take(1)
                    .collect();
            }
        }
        comments.retain(|comment| !self.seen.contains(&key(comment.id)));
        if comments.is_empty() {
            return Ok(());
        }
        for comment in &comments {
            self.seen.push_back(key(comment.id));
            if self.seen.len() > 2048 {
                self.seen.pop_front();
            }
        }

        let pull: api::Pull = api::get(&target).await?;
        let worktree = worktree::prepare(
            &self.worktrees,
            &event.repo,
            &self.repos[&event.repo],
            event.pull,
            &pull.head.sha,
        )
        .await?;
        let history = api::comments(&endpoint).await?;
        let mut error = None;
        for comment in &comments {
            let (routes, request) = agent::route(&self.commands, comment.body.as_deref().unwrap())?;
            let job = Request {
                event: &event,
                pull: &pull,
                worktree: &worktree,
                comment,
                history: &history,
                request,
            };
            for (keyword, command) in routes {
                if let Err(message) = self.reply(&job, &keyword, command).await {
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
        let root = if event.kind == Kind::Timeline {
            0
        } else {
            comment.in_reply_to_id.unwrap_or(comment.id)
        };
        let key = json!([event.repo, event.pull, root, job.pull.head.sha, command]).to_string();
        let previous = session::load(&self.db.lock().unwrap(), &key)
            .map_err(|_| "Cannot read GitHub session")?;
        let after = previous.as_ref().map_or(0, |session| session.after);
        if after >= comment.id {
            return Ok(());
        }
        let mut replies = previous
            .as_ref()
            .map(|session| session.replies.clone())
            .unwrap_or_default();
        let prompt = job.prompt(after, &replies, root);
        let result = process::execute(
            command,
            &prompt,
            job.worktree,
            previous.as_ref().map(|session| session.id.as_str()),
            &self.cancel,
            |id| {
                session::save(&self.db.lock().unwrap(), &key, id, after, &replies)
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
                    .replace("Slack", "GitHub")
            ),
        };
        if root == 0 {
            body.push_str(&format!(
                "\n\n[In reply to your request]({})",
                comment.html_url
            ));
        }
        if let Ok(reply) = &result {
            replies.retain(|id| *id > comment.id);
            session::save(
                &self.db.lock().unwrap(),
                &key,
                &reply.session,
                comment.id,
                &replies,
            )
            .map_err(|_| "Cannot save GitHub session")?;
        }
        let sent = api::post(&destination, &body).await.map_err(
            |_| "GitHub reply could not be confirmed. Check the thread before retrying.",
        )?;
        self.status.lock().unwrap().replies += 1;
        if let Ok(reply) = &result {
            replies.push(sent);
            session::save(
                &self.db.lock().unwrap(),
                &key,
                &reply.session,
                comment.id,
                &replies,
            )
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
}

impl Request<'_> {
    fn prompt(&self, after: u64, replies: &[u64], root: u64) -> String {
        let mut prompt = String::new();
        if after == 0 {
            prompt.push_str("You’re replying to a GitHub pull request comment. Answer the latest request in concise GitHub Markdown. Use the PR, diff, and earlier comments as context.\n\n");
            prompt.push_str(&format!(
                "Pull request: {}#{} — {}\nCommit: {} ({})\n",
                self.event.repo,
                self.event.pull,
                self.pull.title,
                self.pull.head.sha,
                self.pull.head.branch
            ));
            if let Some(path) = &self.comment.path {
                prompt.push_str(&format!("Location: {path}"));
                if let Some(line) = self.comment.line.or(self.comment.original_line) {
                    prompt.push_str(&format!(", line {line}"));
                }
                prompt.push('\n');
            }
            if let Some(diff) = &self.comment.diff_hunk {
                prompt.push_str(&format!("\nDiff:\n{}\n", limit(diff, 8000)));
            }
            if let Some(body) = &self.pull.body {
                prompt.push_str(&format!("\nPR description:\n{}\n", limit(body, 4000)));
            }
        }
        let mut unseen: Vec<_> = self
            .history
            .iter()
            .filter(|comment| {
                comment.id > after
                    && comment.id < self.comment.id
                    && !replies.contains(&comment.id)
                    && (root == 0 || comment.in_reply_to_id.unwrap_or(comment.id) == root)
            })
            .collect();
        unseen.sort_by_key(|comment| comment.id);
        if !unseen.is_empty() {
            prompt.push_str("\nEarlier comments:\n");
            for comment in unseen.iter().rev().take(20).rev() {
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
