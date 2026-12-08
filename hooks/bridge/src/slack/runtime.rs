use super::{
    config::{Config, Event},
    conversation::Conversation,
    errors::{HookError, WorkResult},
    process::{self, Cancel},
    storage::{Job, Request, Storage, job_id, paired_job_id, thread_key, timestamp_key},
};
use serde::Deserialize;
use serde_json::{Value, json};
use std::{
    collections::{HashMap, VecDeque},
    path::Path,
    sync::{Arc, Mutex},
};
use tokio::sync::{Notify, Semaphore, broadcast, watch};

struct Item {
    job: Job,
    cancel: Cancel,
}
struct Inner {
    storage: Storage,
    queues: HashMap<String, VecDeque<Item>>,
    cancels: HashMap<String, Cancel>,
    closed: bool,
    last_error: Option<HookError>,
}
pub struct Runtime {
    pub config: Config,
    inner: Mutex<Inner>,
    pub events: broadcast::Sender<Value>,
    limit: Semaphore,
    idle: Notify,
}
impl Runtime {
    pub fn new(config: Config, folder: &Path) -> Result<Arc<Self>, String> {
        let storage = Storage::open(folder)?;
        let (events, _) = broadcast::channel(128);
        Ok(Arc::new(Self {
            config,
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
    fn queue(inner: &mut Inner, job: Job) -> bool {
        let (cancel, _) = watch::channel(false);
        inner.cancels.insert(job.id.clone(), cancel.clone());
        let new = !inner.queues.contains_key(&job.thread);
        inner
            .queues
            .entry(job.thread.clone())
            .or_default()
            .push_back(Item { job, cancel });
        new
    }
    fn spawn(self: &Arc<Self>, thread: String) {
        let runtime = self.clone();
        tokio::spawn(async move {
            runtime.drain(thread).await;
        });
    }
    pub fn resume(self: &Arc<Self>) -> Result<(), String> {
        let mut inner = self.inner.lock().unwrap();
        let requests = inner.storage.queued()?;
        let mut threads = Vec::new();
        for job in requests {
            let thread = job.thread.clone();
            if Self::queue(&mut inner, job) {
                threads.push(thread);
            }
        }
        drop(inner);
        for thread in threads {
            self.spawn(thread);
        }
        Ok(())
    }
    pub fn recover(&self, value: Value) -> Result<Value, String> {
        #[derive(Deserialize)]
        #[serde(deny_unknown_fields)]
        struct Scope {
            team: String,
            user: String,
        }
        let scope: Scope = serde_json::from_value(value).map_err(|_| "Invalid recovery scope")?;
        let inner = self.inner.lock().unwrap();
        let groups = inner.storage.reply_groups(&scope.team, &scope.user)?;
        let mut jobs = inner
            .storage
            .recover(&scope.team, &scope.user)?
            .into_iter()
            .filter(|job| {
                !groups.iter().any(|group| {
                    group["jobs"]
                        .as_array()
                        .unwrap()
                        .iter()
                        .any(|id| id == job.id.as_str())
                })
            })
            .map(|job| {
                json!({
                    "job":job.id,
                    "stop":job.input.request.eq_ignore_ascii_case("stop"),
                    "event":reply_event(&job.input.event),
                })
            })
            .collect::<Vec<_>>();
        if !groups.is_empty() {
            jobs.extend(groups);
            jobs.sort_by_key(|item| timestamp_key(item["event"]["ts"].as_str().unwrap()));
        }
        Ok(json!({"jobs":jobs}))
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
                && inner.storage.pending(&thread)?.iter().any(|job| {
                    job.input
                        .project
                        .as_ref()
                        .is_some_and(|project| project != &conversation.workspace)
                })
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
    pub fn submit(self: &Arc<Self>, value: Value) -> Result<Value, String> {
        let event: Event = serde_json::from_value(value).map_err(|_| "Invalid message envelope")?;
        event.validate()?;
        let id = job_id(&event);
        let thread = thread_key(&event);
        let mut inner = self.inner.lock().unwrap();
        if inner.closed {
            return Err("Bridge is stopping".into());
        }
        if let Some(previous) = inner.storage.status(&id)? {
            return Ok(inner.storage.reply_group(&id)?.unwrap_or(previous));
        }
        let route = self.config.route(&event.text)?;
        let paired = route.commands.len() == 2;
        let jobs: Vec<_> = route
            .commands
            .into_iter()
            .enumerate()
            .map(|(index, (keyword, command))| {
                let mut event = event.clone();
                if paired {
                    event.text = format!("{keyword} {}", route.request);
                }
                Job {
                    id: if index == 0 {
                        id.clone()
                    } else {
                        paired_job_id(&id, &keyword)
                    },
                    thread: thread.clone(),
                    input: Request {
                        event,
                        command: command.clone(),
                        project: route.project.clone(),
                        request: route.request.into(),
                        workspace: self.config.workspace.clone(),
                    },
                }
            })
            .collect();
        if !paired && route.request.eq_ignore_ascii_case("stop") {
            let stopped = inner.storage.stop(&id, &thread, &jobs[0].input)?;
            for job in stopped {
                if let Some(cancel) = inner.cancels.get(&job) {
                    cancel.send_replace(true);
                }
                let _ = self.events.send(json!({"type":"job","job":job}));
            }
            return inner
                .storage
                .status(&id)?
                .ok_or("Stop receipt is missing".into());
        }
        let group = paired.then(|| {
            json!({
                "group":id,
                "jobs":jobs.iter().map(|job| &job.id).collect::<Vec<_>>(),
                "event":reply_event(&event),
            })
        });
        let queued = inner.storage.admit(&jobs, group.as_ref())?;
        let mut spawn = false;
        for (job, &queued) in jobs.into_iter().zip(&queued) {
            if queued {
                spawn |= Self::queue(&mut inner, job);
            }
        }
        drop(inner);
        if spawn {
            self.spawn(thread);
        }
        Ok(group.unwrap_or_else(
            || json!({"job":id,"status":if queued[0] { "queued" } else { "cancelled" }}),
        ))
    }
    async fn drain(self: Arc<Self>, thread: String) {
        loop {
            let (first, second) = {
                let mut inner = self.inner.lock().unwrap();
                let queue = inner.queues.get_mut(&thread).unwrap();
                let Some(first) = queue.pop_front() else {
                    inner.queues.remove(&thread);
                    return;
                };
                let second =
                    queue.pop_front_if(|next| next.job.input.event.ts == first.job.input.event.ts);
                (first, second)
            };
            let _permit = self
                .limit
                .acquire_many(1 + u32::from(second.is_some()))
                .await
                .unwrap();
            if let Some(second) = second {
                tokio::join!(self.finish(first), self.finish(second));
            } else {
                self.finish(first).await;
            }
        }
    }
    async fn finish(&self, item: Item) {
        if let Err(error) = self.run(&item).await {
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
    async fn run(&self, item: &Item) -> WorkResult<()> {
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
        let reply = process::execute(
            &input.command,
            &prompt,
            &conversation.workspace,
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
        let author = reply.author();
        let answer = conversation.answer(reply);
        let mut inner = self.inner.lock().unwrap();
        if *item.cancel.borrow() {
            return Ok(());
        }
        inner
            .storage
            .complete(&job.id, &job.thread, &session, &answer, author)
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
                .is_some_and(|job| job["status"] == "cancelled")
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
    pub fn cleaned(&self, job: &str) -> Result<Value, String> {
        Ok(json!({"ok":self.inner.lock().unwrap().storage.clean_reaction(job)?}))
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

fn reply_event(event: &Event) -> Value {
    json!({"channel":event.channel,"ts":event.ts,"thread_ts":event.thread_ts})
}
