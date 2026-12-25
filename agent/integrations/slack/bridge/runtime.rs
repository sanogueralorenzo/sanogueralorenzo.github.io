use super::{
    config::{Config, Event},
    conversation::Conversation,
    storage::{
        Job, ReplyTarget, Request, Storage, Submission, job_id, paired_job_id, thread_key,
        timestamp_key,
    },
    worktree::Worktrees,
};
use crate::agent::{
    errors::{HookError, WorkResult},
    process::{self, Cancel},
};
use crate::git::Worktree;
use serde::Deserialize;
use serde_json::{Value, json};
use std::{
    collections::{HashMap, VecDeque},
    path::{Path, PathBuf},
    sync::{Arc, Mutex},
};
use tokio::sync::{Notify, OnceCell, Semaphore, broadcast, watch};

struct Item {
    job: Job,
    cancel: Cancel,
}
struct Inner {
    storage: Storage,
    queues: HashMap<String, VecDeque<Vec<Item>>>,
    cancels: HashMap<String, Cancel>,
    closed: bool,
    last_error: Option<HookError>,
}
pub struct Runtime {
    pub config: Config,
    worktrees: Worktrees,
    inner: Mutex<Inner>,
    pub events: broadcast::Sender<Value>,
    limit: Semaphore,
    idle: Notify,
}
impl Runtime {
    pub fn new(config: Config, folder: &Path, worktrees: PathBuf) -> Result<Arc<Self>, String> {
        let storage = Storage::open(folder)?;
        let (events, _) = broadcast::channel(128);
        Ok(Arc::new(Self {
            config,
            worktrees: Worktrees::new(worktrees),
            inner: Mutex::new(Inner {
                storage,
                queues: HashMap::new(),
                cancels: HashMap::new(),
                closed: false,
                last_error: None,
            }),
            events,
            limit: Semaphore::new(8),
            idle: Notify::new(),
        }))
    }
    fn queue(inner: &mut Inner, thread: &str, jobs: Vec<Job>) -> bool {
        if jobs.is_empty() {
            return false;
        }
        let items = jobs
            .into_iter()
            .map(|job| {
                let (cancel, _) = watch::channel(false);
                inner.cancels.insert(job.id.clone(), cancel.clone());
                Item { job, cancel }
            })
            .collect();
        let new = !inner.queues.contains_key(thread);
        inner
            .queues
            .entry(thread.into())
            .or_default()
            .push_back(items);
        new
    }
    fn spawn(self: &Arc<Self>, thread: String) {
        let runtime = self.clone();
        tokio::spawn(async move {
            runtime.drain(thread).await;
        });
    }
    pub fn recover(&self, value: Value) -> Result<Vec<Submission>, String> {
        #[derive(Deserialize)]
        #[serde(deny_unknown_fields)]
        struct Scope {
            team: String,
            user: String,
        }
        let scope: Scope = serde_json::from_value(value).map_err(|_| "Invalid recovery scope")?;
        self.inner
            .lock()
            .unwrap()
            .storage
            .recover(&scope.team, &scope.user)
    }
    pub fn history(&self, value: Value) -> Result<Value, String> {
        let event: Event = serde_json::from_value(value).map_err(|_| "Invalid message envelope")?;
        event.validate()?;
        let route = self.config.route(&event.text)?;
        let thread = thread_key(&event);
        let inner = self.inner.lock().unwrap();
        let mut checkpoints = Vec::new();
        for (_, command) in route.commands {
            let conversation = Conversation::select(
                &inner.storage,
                &thread,
                command,
                route.project.as_deref(),
                &self.config.workspace,
            )?;
            let Some(after) = conversation.history_after() else {
                return Ok(json!({"after":null}));
            };
            if route.project.is_none()
                && inner
                    .storage
                    .pending_project_switch(&thread, &conversation.workspace)?
            {
                return Ok(json!({"after":null}));
            }
            checkpoints.push(after.to_owned());
        }
        Ok(json!({"after":checkpoints.into_iter().min_by_key(|ts| timestamp_key(ts))}))
    }
    pub fn status(&self, job: &str) -> Result<Option<Value>, String> {
        self.inner.lock().unwrap().storage.status(job)
    }
    pub fn last_error(&self) -> Value {
        self.inner
            .lock()
            .unwrap()
            .last_error
            .as_ref()
            .map(HookError::public)
            .unwrap_or(Value::Null)
    }
    pub fn submit(self: &Arc<Self>, value: Value) -> Result<Submission, String> {
        let event: Event = serde_json::from_value(value).map_err(|_| "Invalid message envelope")?;
        event.validate()?;
        let id = job_id(&event);
        let thread = thread_key(&event);
        let mut inner = self.inner.lock().unwrap();
        if inner.closed {
            return Err("Bridge is stopping".into());
        }
        if let Some(submission) = inner.storage.submission(&id)? {
            return Ok(submission);
        }
        let route = self.config.route(&event.text)?;
        let stop = route.commands.len() == 1 && route.request.eq_ignore_ascii_case("stop");
        let jobs: Vec<_> = route
            .commands
            .into_iter()
            .enumerate()
            .map(|(index, (keyword, command))| Job {
                id: if index == 0 {
                    id.clone()
                } else {
                    paired_job_id(&id, &keyword)
                },
                keyword,
                thread: thread.clone(),
                input: Request {
                    event: event.clone(),
                    command: command.clone(),
                    project: route.project.clone(),
                    request: route.request.clone(),
                    workspace: self.config.workspace.clone(),
                },
            })
            .collect();
        let mut submission = Submission {
            id,
            jobs: jobs.iter().map(|job| job.id.clone()).collect(),
            event: ReplyTarget {
                channel: event.channel,
                ts: event.ts,
                thread_ts: event.thread_ts,
            },
            stop,
            pending: true,
        };
        if stop {
            for job in inner.storage.stop(&thread, &submission, &jobs[0].keyword)? {
                if let Some(cancel) = inner.cancels.get(&job) {
                    cancel.send_replace(true);
                }
                let _ = self.events.send(json!({"type":"job","job":job}));
            }
            return Ok(submission);
        }
        let queued = inner.storage.admit(&thread, &mut submission, jobs)?;
        let spawn = Self::queue(&mut inner, &thread, queued);
        drop(inner);
        if spawn {
            self.spawn(thread);
        }
        Ok(submission)
    }
    async fn drain(self: Arc<Self>, thread: String) {
        loop {
            let items = {
                let mut inner = self.inner.lock().unwrap();
                let queue = inner.queues.get_mut(&thread).unwrap();
                let Some(items) = queue.pop_front() else {
                    inner.queues.remove(&thread);
                    return;
                };
                items
            };
            let _permit = self.limit.acquire_many(items.len() as u32).await.unwrap();
            let worktree = OnceCell::new();
            let mut items = items.into_iter();
            let first = items.next().unwrap();
            if let Some(second) = items.next() {
                tokio::join!(
                    self.finish(first, &worktree),
                    self.finish(second, &worktree)
                );
            } else {
                self.finish(first, &worktree).await;
            }
        }
    }
    async fn finish(&self, item: Item, worktree: &OnceCell<Worktree>) {
        if let Err(error) = self.run(&item, worktree).await {
            let mut inner = self.inner.lock().unwrap();
            let error = if inner.closed {
                HookError::new("interrupted")
            } else {
                error
            };
            if !*item.cancel.borrow() || inner.closed {
                eprintln!("{}", error.public()["message"].as_str().unwrap());
                inner.last_error = Some(error.clone());
                if let Err(message) = inner.storage.fail(&item.job.id, &error) {
                    eprintln!("{message}");
                }
            }
        }
        self.inner.lock().unwrap().cancels.remove(&item.job.id);
        let _ = self.events.send(json!({"type":"job","job":item.job.id}));
        self.idle.notify_one();
    }
    async fn run(&self, item: &Item, worktree: &OnceCell<Worktree>) -> WorkResult<()> {
        if *item.cancel.borrow() {
            return Ok(());
        }
        let job = &item.job;
        let input = &job.input;
        let (conversation, receipts) = {
            let inner = self.inner.lock().unwrap();
            if inner.closed {
                return Ok(());
            }
            if !inner
                .storage
                .start(&job.id)
                .map_err(|_| HookError::new("command_failed"))?
            {
                return Ok(());
            }
            let conversation = Conversation::select(
                &inner.storage,
                &job.thread,
                &input.command,
                input.project.as_deref(),
                &input.workspace,
            )
            .map_err(|_| HookError::new("command_failed"))?;
            let receipts = inner
                .storage
                .reply_receipts(&job.thread, &input.event.messages)
                .map_err(|_| HookError::new("command_failed"))?;
            (conversation, receipts)
        };
        let prompt = conversation.prompt(input, &receipts)?;
        let worktree = worktree
            .get_or_try_init(|| {
                self.worktrees
                    .prepare(&conversation.workspace, &job.thread, &item.cancel)
            })
            .await?;
        if *item.cancel.borrow() {
            return Ok(());
        }
        let mut reply = process::execute(
            "Slack",
            &input.command,
            &worktree.prompt(prompt),
            &worktree.directory,
            conversation.resume().map(|s| s.session_id.as_str()),
            &item.cancel,
            |returned| {
                self.inner
                    .lock()
                    .unwrap()
                    .storage
                    .checkpoint(&job.id, &job.thread, &conversation.checkpoint(returned))
                    .map_err(|_| HookError::new("command_failed"))
            },
        )
        .await?;
        let session = conversation.completed(&reply.session, &input.event.ts);
        let author = reply.author.clone();
        worktree.warn(&mut reply.answer);
        let answer = conversation.answer(reply);
        let mut inner = self.inner.lock().unwrap();
        if *item.cancel.borrow() {
            return Ok(());
        }
        inner
            .storage
            .complete(&job.id, &job.thread, &session, &answer, author.as_deref())
            .map_err(|_| HookError::new("command_failed"))?;
        inner.last_error = None;
        Ok(())
    }
    pub fn claim(&self, job: &str) -> Result<Value, String> {
        let inner = self.inner.lock().unwrap();
        let claimed = inner.storage.claim(job)?;
        if !claimed
            && inner
                .storage
                .status(job)?
                .is_none_or(|job| job["status"] == "cancelled")
        {
            return Ok(json!({"claimed":false,"cancelled":true}));
        }
        Ok(json!({"claimed":claimed}))
    }
    pub fn delivered(&self, job: &str, ts: &str) -> Result<Value, String> {
        if !super::config::timestamp(ts) {
            return Err("Invalid reply timestamp".into());
        }
        Ok(json!({"ok":self.inner.lock().unwrap().storage.delivered(job,ts)?}))
    }
    pub fn cleaned(&self, submission: &str) -> Result<Value, String> {
        Ok(json!({"ok":self.inner.lock().unwrap().storage.clean_reaction(submission)?}))
    }
    pub async fn close(&self) {
        {
            let mut inner = self.inner.lock().unwrap();
            inner.closed = true;
            for cancel in inner.cancels.values() {
                cancel.send_replace(true);
            }
        }
        loop {
            let notified = self.idle.notified();
            if self.inner.lock().unwrap().cancels.is_empty() {
                break;
            }
            notified.await;
        }
    }
}
