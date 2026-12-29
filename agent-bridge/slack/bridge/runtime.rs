use super::{
    Claimed, History,
    config::{Config, Event, Route},
    conversation::Conversation,
    storage::{
        Job, ReplyTarget, Request, Status, Storage, Submission, job_id, paired_job_id, thread_key,
        timestamp_key,
    },
    worktree::Worktrees,
};
use crate::agent::{
    Command,
    errors::{HookError, WorkResult},
    process::{self, Cancel},
};
use crate::git::Worktree;
use std::{
    collections::{HashMap, VecDeque},
    path::{Path, PathBuf},
    sync::{Arc, Mutex},
};
use tokio::sync::{Notify, OnceCell, broadcast, watch};

struct Inner {
    storage: Storage,
    queue: VecDeque<Vec<Job>>,
    running: HashMap<String, (String, Cancel)>,
    closed: bool,
    last_error: Option<HookError>,
}
pub struct Runtime {
    pub config: Config,
    worktrees: Worktrees,
    inner: Mutex<Inner>,
    pub events: broadcast::Sender<String>,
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
                queue: VecDeque::new(),
                closed: false,
                running: HashMap::new(),
                last_error: None,
            }),
            events,
            idle: Notify::new(),
        }))
    }
    pub fn recover(&self, team: &str, user: &str) -> Result<Vec<Submission>, String> {
        self.inner.lock().unwrap().storage.recover(team, user)
    }
    fn route(
        &self,
        event: &Event,
        thread: &str,
        storage: &Storage,
    ) -> Result<Option<Route<'_>>, String> {
        let Some(route) = self.config.route(&event.text) else {
            return Ok(None);
        };
        if !route.stop && route.project.is_none() {
            if event.ts == event.thread_ts {
                return Ok(None);
            }
            let Some(session) = storage.latest_session(thread)? else {
                return Ok(None);
            };
            if !self
                .config
                .projects
                .values()
                .any(|path| path == &session.workspace)
            {
                return Ok(None);
            }
        }
        Ok(Some(route))
    }
    pub fn history(&self, event: Event) -> Result<Option<History>, String> {
        event.validate()?;
        let thread = thread_key(&event);
        let inner = self.inner.lock().unwrap();
        let Some(route) = self.route(&event, &thread, &inner.storage)? else {
            return Ok(None);
        };
        if route.stop {
            return Ok(None);
        }
        let mut earliest: Option<String> = None;
        for (_, command) in route.commands {
            let conversation =
                Conversation::select(&inner.storage, &thread, command, route.project.as_deref())?;
            let Some(after) = conversation.history_after() else {
                return Ok(Some(History { after: None }));
            };
            if route.project.is_none()
                && inner
                    .storage
                    .pending_project_switch(&thread, &conversation.workspace)?
            {
                return Ok(Some(History { after: None }));
            }
            if earliest
                .as_deref()
                .is_none_or(|ts| timestamp_key(after) < timestamp_key(ts))
            {
                earliest = Some(after.to_owned());
            }
        }
        Ok(Some(History { after: earliest }))
    }
    pub fn status(&self, job: &str) -> Result<Option<Status>, String> {
        self.inner.lock().unwrap().storage.status(job)
    }
    pub fn last_error(&self) -> Option<HookError> {
        self.inner.lock().unwrap().last_error.clone()
    }
    pub fn submit(self: &Arc<Self>, mut event: Event) -> Result<Option<Submission>, String> {
        event.validate()?;
        let thread = thread_key(&event);
        let mut inner = self.inner.lock().unwrap();
        if inner.closed {
            return Err("Bridge is stopping".into());
        }
        let Some(route) = self.route(&event, &thread, &inner.storage)? else {
            return Ok(None);
        };
        let id = job_id(&event);
        if let Some(submission) = inner.storage.submission(&id)? {
            return Ok(Some(submission));
        }
        let stop = route.stop;
        let target = ReplyTarget {
            channel: event.channel.clone(),
            ts: event.ts.clone(),
            thread_ts: event.thread_ts.clone(),
        };
        event.text = route.request;
        let input = Arc::new(Request {
            event,
            thread: thread.clone(),
            project: route.project,
        });
        let jobs: Vec<_> = route
            .commands
            .into_iter()
            .enumerate()
            .map(|(index, (keyword, _))| Job {
                id: if index == 0 {
                    id.clone()
                } else {
                    paired_job_id(&id, &keyword)
                },
                keyword,
                input: input.clone(),
            })
            .collect();
        let mut submission = Submission {
            id,
            jobs: jobs.iter().map(|job| job.id.clone()).collect(),
            event: target,
            stop,
            pending: true,
        };
        if stop {
            let stopped = inner.storage.stop(&thread, &submission, &jobs[0].keyword)?;
            inner.queue.retain_mut(|batch| {
                batch.retain(|job| !stopped.contains(&job.id));
                !batch.is_empty()
            });
            for id in stopped {
                if let Some((_, cancel)) = inner.running.get(&id) {
                    cancel.send_replace(true);
                }
                let _ = self.events.send(id);
            }
        } else {
            let queued = inner.storage.admit(&thread, &mut submission, jobs)?;
            if !queued.is_empty() {
                inner.queue.push_back(queued);
            }
        }
        self.schedule(&mut inner);
        Ok(Some(submission))
    }

    fn schedule(self: &Arc<Self>, inner: &mut Inner) {
        const LIMIT: usize = 8;
        while inner.running.len() < LIMIT {
            let Some(index) = inner.queue.iter().position(|jobs| {
                !inner
                    .running
                    .values()
                    .any(|(thread, _)| thread == &jobs[0].input.thread)
            }) else {
                return;
            };
            if inner.running.len() + inner.queue[index].len() > LIMIT {
                return;
            }
            let mut jobs = inner.queue.remove(index).unwrap().into_iter().map(|job| {
                let (cancel, _) = watch::channel(false);
                inner
                    .running
                    .insert(job.id.clone(), (job.input.thread.clone(), cancel.clone()));
                (job, cancel)
            });
            let first = jobs.next().unwrap();
            let second = jobs.next();
            let runtime = self.clone();
            tokio::spawn(async move {
                let worktree = OnceCell::new();
                if let Some(second) = second {
                    tokio::join!(
                        runtime.finish(first, &worktree),
                        runtime.finish(second, &worktree)
                    );
                } else {
                    runtime.finish(first, &worktree).await;
                }
            });
        }
    }

    async fn finish(self: &Arc<Self>, (job, cancel): (Job, Cancel), worktree: &OnceCell<Worktree>) {
        let result = self
            .run(
                &job.id,
                &self.config.commands[&job.keyword],
                job.input,
                &cancel,
                worktree,
            )
            .await;
        let mut inner = self.inner.lock().unwrap();
        inner.running.remove(&job.id);
        if !*cancel.borrow() {
            if let Err(error) = result {
                eprintln!("{}", error.message);
                if let Err(message) = inner.storage.fail(&job.id, &error) {
                    eprintln!("{message}");
                }
                inner.last_error = Some(error);
            }
            let _ = self.events.send(job.id);
        }
        self.schedule(&mut inner);
        if inner.running.is_empty() {
            self.idle.notify_one();
        }
    }
    async fn run(
        &self,
        id: &str,
        command: &Command,
        input: Arc<Request>,
        cancel: &Cancel,
        worktree: &OnceCell<Worktree>,
    ) -> WorkResult<()> {
        let (conversation, prompt) = {
            let inner = self.inner.lock().unwrap();
            if inner.closed {
                return Ok(());
            }
            if !inner
                .storage
                .start(id)
                .map_err(|_| HookError::new("command_failed"))?
            {
                return Ok(());
            }
            let conversation = Conversation::select(
                &inner.storage,
                &input.thread,
                command,
                input.project.as_deref(),
            )
            .map_err(|_| HookError::new("command_failed"))?;
            let (receipts, sessions) = if input.event.messages.is_empty() {
                Default::default()
            } else {
                (
                    inner
                        .storage
                        .reply_receipts(&input.thread)
                        .map_err(|_| HookError::new("command_failed"))?,
                    inner
                        .storage
                        .session_ids(&input.thread)
                        .map_err(|_| HookError::new("command_failed"))?,
                )
            };
            let prompt = conversation.prompt(&input, &receipts, &sessions)?;
            (conversation, prompt)
        };
        let thread = input.thread.clone();
        let ts = input.event.ts.clone();
        let title_request = (conversation.resume().is_none() && command.uses_adapter("claude.py"))
            .then(|| input.event.text.clone());
        drop(input);
        let worktree = tokio::select! {
            biased;
            _=process::cancelled(cancel)=>return Ok(()),
            result=worktree.get_or_try_init(||self.worktrees.prepare(&conversation.workspace,&thread))=>result?,
        };
        if *cancel.borrow() {
            return Ok(());
        }
        let mut reply = process::execute(
            command,
            worktree.prompt(prompt),
            &worktree.directory,
            conversation.resume().map(|s| s.session_id.as_str()),
            None,
            cancel,
            |returned| {
                self.inner
                    .lock()
                    .unwrap()
                    .storage
                    .checkpoint(id, &thread, &conversation.checkpoint(returned))
                    .map_err(|_| HookError::new("command_failed"))
            },
        )
        .await?;
        let session = conversation.completed(&reply.session, &ts);
        let author = reply.author();
        worktree.warn(&mut reply.answer);
        let answer = conversation.answer(reply);
        let mut inner = self.inner.lock().unwrap();
        if *cancel.borrow() {
            return Ok(());
        }
        inner
            .storage
            .complete(id, &thread, &session, &answer, author)
            .map_err(|_| HookError::new("command_failed"))?;
        inner.last_error = None;
        if let Some(request) = title_request
            && author == Some("Claude")
        {
            super::title::rename(worktree.directory.clone(), session.session_id, request);
        }
        Ok(())
    }
    pub fn claim(&self, job: &str) -> Result<Claimed, String> {
        let inner = self.inner.lock().unwrap();
        let claimed = inner.storage.claim(job)?;
        let cancelled =
            !claimed && matches!(inner.storage.status(job)?, None | Some(Status::Cancelled));
        Ok(Claimed { claimed, cancelled })
    }
    pub fn delivered(&self, job: &str, ts: &str) -> Result<bool, String> {
        self.inner.lock().unwrap().storage.delivered(job, ts)
    }
    pub fn cleaned(&self, submission: &str) -> Result<bool, String> {
        self.inner
            .lock()
            .unwrap()
            .storage
            .clean_reaction(submission)
    }
    pub async fn close(&self) {
        {
            let mut inner = self.inner.lock().unwrap();
            inner.closed = true;
            inner.queue.clear();
            for (_, cancel) in inner.running.values() {
                cancel.send_replace(true);
            }
        }
        loop {
            let notified = self.idle.notified();
            if self.inner.lock().unwrap().running.is_empty() {
                break;
            }
            notified.await;
        }
    }
}
