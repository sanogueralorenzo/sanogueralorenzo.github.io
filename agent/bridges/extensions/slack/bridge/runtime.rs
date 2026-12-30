use super::{
    Claimed, History,
    config::Config,
    conversation::{self, Conversation},
    jobs::{Job, Jobs, Status, Submission},
    message::{Event, Request, timestamp_key},
    worktree::Worktrees,
};
use crate::agent::{
    errors::{HookError, WorkResult},
    process::{self, Cancel},
};
use crate::git::Worktree;
use std::{
    collections::{HashMap, VecDeque},
    path::PathBuf,
    sync::{Arc, Mutex},
};
use tokio::sync::{Notify, OnceCell, broadcast, watch};

#[derive(Default)]
struct Inner {
    jobs: Jobs,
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
    pub fn new(config: Config, worktrees: PathBuf) -> Arc<Self> {
        let (events, _) = broadcast::channel(128);
        Arc::new(Self {
            config,
            worktrees: Worktrees::new(worktrees),
            inner: Mutex::default(),
            events,
            idle: Notify::new(),
        })
    }
    pub fn recover(&self, team: &str, user: &str) -> Vec<Submission> {
        self.inner.lock().unwrap().jobs.recover(team, user)
    }
    pub fn history(&self, event: Event) -> Result<Option<History>, String> {
        event.validate()?;
        let thread = event.thread_key();
        let inner = self.inner.lock().unwrap();
        let Some(route) = self
            .config
            .route(&event, || inner.jobs.thread_project(&thread))
        else {
            return Ok(None);
        };
        let Some(project) = route.project.as_deref() else {
            return Ok(None);
        };
        let sessions = inner.jobs.sessions.for_thread(&thread);
        let mut earliest: Option<String> = None;
        for (_, command) in route.commands {
            let conversation = Conversation::select(sessions, command, project);
            let Some(after) = conversation.history_after() else {
                return Ok(Some(History { after: None }));
            };
            if earliest
                .as_deref()
                .is_none_or(|ts| timestamp_key(after) < timestamp_key(ts))
            {
                earliest = Some(after.to_owned());
            }
        }
        Ok(Some(History { after: earliest }))
    }
    pub fn status(&self, job: &str) -> Option<Status> {
        self.inner.lock().unwrap().jobs.status(job)
    }
    pub fn last_error(&self) -> Option<HookError> {
        self.inner.lock().unwrap().last_error.clone()
    }
    pub fn submit(self: &Arc<Self>, event: Event) -> Result<Option<Submission>, String> {
        event.validate()?;
        let thread = event.thread_key();
        let mut inner = self.inner.lock().unwrap();
        if inner.closed {
            return Err("Bridge is stopping".into());
        }
        let Some(route) = self
            .config
            .route(&event, || inner.jobs.thread_project(&thread))
        else {
            return Ok(None);
        };
        let id = event.job_id();
        if let Some(submission) = inner.jobs.submission(&id) {
            return Ok(Some(submission));
        }
        let stop = route.stop;
        let jobs = Job::batch(event, thread, id, route);
        let submission = if stop {
            let (submission, stopped) = inner.jobs.stop(&jobs[0]);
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
            submission
        } else {
            let (submission, queued) = inner.jobs.admit(jobs)?;
            if !queued.is_empty() {
                inner.queue.push_back(queued);
            }
            submission
        };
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
            .run(&job.id, &job.keyword, job.input, &cancel, worktree)
            .await;
        let mut inner = self.inner.lock().unwrap();
        inner.running.remove(&job.id);
        if !*cancel.borrow() {
            if let Err(error) = result {
                eprintln!("{}", error.message);
                inner.jobs.fail(&job.id, error.clone());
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
        keyword: &str,
        input: Arc<Request>,
        cancel: &Cancel,
        worktree: &OnceCell<Worktree>,
    ) -> WorkResult<()> {
        let (conversation, prompt) = {
            let mut inner = self.inner.lock().unwrap();
            if inner.closed || !inner.jobs.start(id) {
                return Ok(());
            }
            let conversation = Conversation::select(
                inner.jobs.sessions.for_thread(&input.thread),
                &self.config.commands.entries[keyword],
                input
                    .project
                    .as_deref()
                    .ok_or_else(|| HookError::new("command_failed"))?,
            );
            let prompt = conversation.prompt(&input, &inner.jobs.sessions)?;
            (conversation, prompt)
        };
        let thread = input.thread.clone();
        let ts = input.event.ts.clone();
        let title = conversation
            .resume()
            .is_none()
            .then(|| conversation::title(&input.event.text));
        drop(input);
        let worktree = tokio::select! {
            biased;
            _ = process::cancelled(cancel) => return Ok(()),
            result = worktree.get_or_try_init(|| self.worktrees.prepare(&conversation.workspace, &thread)) => result?,
        };
        if *cancel.borrow() {
            return Ok(());
        }
        let reply = self
            .config
            .commands
            .execute(
                agent_engine::Execution {
                    command: keyword,
                    prompt: worktree.prompt(prompt),
                    cwd: &worktree.directory,
                    session: conversation.resume(),
                    title: title.as_deref(),
                },
                cancel,
                |returned| {
                    self.inner.lock().unwrap().jobs.record(
                        id,
                        conversation.session(returned, None),
                        None,
                    )
                },
            )
            .await?;
        let session = conversation.session(&reply.session, Some(&ts));
        let answer = conversation.answer(reply, worktree);
        let mut inner = self.inner.lock().unwrap();
        if *cancel.borrow() {
            return Ok(());
        }
        inner.jobs.record(id, session, Some(answer));
        inner.last_error = None;
        Ok(())
    }
    pub fn claim(&self, job: &str) -> Claimed {
        let mut inner = self.inner.lock().unwrap();
        let claimed = inner.jobs.claim(job);
        let cancelled =
            !claimed && matches!(inner.jobs.status(job), None | Some(Status::Cancelled));
        Claimed { claimed, cancelled }
    }
    pub fn delivered(&self, job: &str, ts: &str) -> bool {
        self.inner.lock().unwrap().jobs.delivered(job, ts)
    }
    pub fn cleaned(&self, submission: &str) -> bool {
        self.inner.lock().unwrap().jobs.clean_reaction(submission)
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
