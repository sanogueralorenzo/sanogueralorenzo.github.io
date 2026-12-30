use super::{
    RECENT,
    config::Route,
    conversation::Answer,
    message::{Event, Request, timestamp_key},
    session::{ReplyReceipt, Session, Sessions},
};
use crate::agent::errors::HookError;
use serde::Serialize;
use sha2::{Digest, Sha256};
use std::{
    collections::{HashMap, HashSet, VecDeque},
    path::PathBuf,
    sync::Arc,
    time::{Duration, Instant},
};

pub struct Job {
    pub id: String,
    pub keyword: String,
    pub input: Arc<Request>,
}

impl Job {
    pub fn batch(event: Event, thread: String, id: String, route: Route<'_>) -> Vec<Self> {
        let input = Arc::new(Request {
            event: Event {
                text: route.request,
                ..event
            },
            thread,
            project: route.project,
        });
        route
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
            .collect()
    }
}

fn paired_job_id(id: &str, keyword: &str) -> String {
    let hash = Sha256::new()
        .chain_update(id)
        .chain_update(":")
        .chain_update(keyword)
        .finalize();
    format!("{hash:x}")
}

#[derive(Clone, Serialize)]
struct ReplyTarget {
    channel: String,
    ts: String,
    thread_ts: String,
}
#[derive(Clone, Serialize)]
pub struct Submission {
    id: String,
    jobs: Vec<String>,
    event: ReplyTarget,
    stop: bool,
    pending: bool,
}

#[derive(Clone, Serialize)]
#[serde(tag = "status", rename_all = "lowercase")]
pub enum Status {
    Queued,
    Running,
    Ready { answer: String },
    Failed { keyword: String, error: HookError },
    Sending,
    Delivered,
    Cancelled,
}
impl Status {
    fn active(&self) -> bool {
        matches!(
            self,
            Self::Queued | Self::Running | Self::Ready { .. } | Self::Failed { .. }
        )
    }
}

struct JobState {
    thread: String,
    ts: [u8; 21],
    keyword: String,
    project: Option<PathBuf>,
    status: Status,
    receipt: Option<ReplyReceipt>,
    claimed: Option<Instant>,
}

impl JobState {
    fn new(job: &Job, ts: [u8; 21], status: Status, receipt: Option<ReplyReceipt>) -> Self {
        Self {
            thread: job.input.thread.clone(),
            ts,
            keyword: job.keyword.clone(),
            project: job.input.project.clone(),
            status,
            receipt,
            claimed: None,
        }
    }

    fn expired(&self) -> bool {
        !self.status.active()
            && self
                .claimed
                .is_none_or(|t| t.elapsed() >= Duration::from_secs(60))
    }
}

struct Record {
    team: String,
    user: String,
    submission: Submission,
}

#[derive(Default)]
pub struct Jobs {
    pub sessions: Sessions,
    submissions: VecDeque<Record>,
    states: HashMap<String, JobState>,
    stops: HashMap<(String, String), [u8; 21]>,
}

impl Jobs {
    pub fn submission(&self, id: &str) -> Option<Submission> {
        self.submissions
            .iter()
            .rev()
            .find(|r| r.submission.id == id)
            .map(|r| r.submission.clone())
    }

    pub fn recover(&self, team: &str, user: &str) -> Vec<Submission> {
        self.submissions
            .iter()
            .filter(|r| r.team == team && r.user == user && r.submission.pending)
            .map(|r| r.submission.clone())
            .collect()
    }

    pub fn thread_project(&self, thread: &str) -> Option<PathBuf> {
        let pending = self
            .submissions
            .iter()
            .rev()
            .filter(|record| record.submission.pending)
            .flat_map(|record| &record.submission.jobs)
            .map(|id| &self.states[id])
            .find(|job| {
                job.thread == thread && matches!(job.status, Status::Queued | Status::Running)
            })
            .and_then(|job| job.project.clone());
        pending.or_else(|| {
            self.sessions
                .for_thread(thread)
                .last()
                .map(|s| s.workspace.clone())
        })
    }

    pub fn status(&self, job: &str) -> Option<Status> {
        self.states.get(job).map(|j| j.status.clone())
    }

    pub fn clean_reaction(&mut self, id: &str) -> bool {
        let Some(record) = self.submissions.iter_mut().find(|r| r.submission.id == id) else {
            return false;
        };
        if record
            .submission
            .jobs
            .iter()
            .any(|id| self.states[id].status.active())
        {
            return false;
        }
        record.submission.pending = false;
        true
    }

    fn remember(&mut self, jobs: &[Job], stop: bool) -> Submission {
        let event = &jobs[0].input.event;
        let submission = Submission {
            id: jobs[0].id.clone(),
            jobs: jobs.iter().map(|job| job.id.clone()).collect(),
            event: ReplyTarget {
                channel: event.channel.clone(),
                ts: event.ts.clone(),
                thread_ts: event.thread_ts.clone(),
            },
            stop,
            pending: jobs.iter().any(|job| self.states[&job.id].status.active()),
        };
        while self.submissions.len() >= RECENT
            && let Some(index) = self
                .submissions
                .iter()
                .position(|r| r.submission.jobs.iter().all(|id| self.states[id].expired()))
        {
            for id in self.submissions.remove(index).unwrap().submission.jobs {
                self.states.remove(&id);
            }
        }
        self.submissions.push_back(Record {
            team: event.team.clone(),
            user: event.user.clone(),
            submission: submission.clone(),
        });
        submission
    }

    pub fn admit(&mut self, jobs: Vec<Job>) -> Result<(Submission, Vec<Job>), String> {
        let input = &jobs[0].input;
        let ts = timestamp_key(&input.event.ts);
        let states: Vec<_> = jobs
            .iter()
            .map(|job| {
                let cancelled = self
                    .stops
                    .get(&(input.thread.clone(), job.keyword.clone()))
                    .is_some_and(|stop| *stop > ts);
                let status = if cancelled {
                    Status::Cancelled
                } else {
                    Status::Queued
                };
                (job.id.clone(), JobState::new(job, ts, status, None))
            })
            .collect();
        let active = self.states.values().filter(|j| j.status.active()).count();
        let queued = states.iter().filter(|(_, j)| j.status.active()).count();
        if queued > 0 && active + queued > 100 {
            return Err("Command queue is full".into());
        }
        self.states.extend(states);
        let submission = self.remember(&jobs, false);
        let pending = jobs
            .into_iter()
            .filter(|job| matches!(self.states[&job.id].status, Status::Queued))
            .collect();
        Ok((submission, pending))
    }

    pub fn stop(&mut self, stop: &Job) -> (Submission, HashSet<String>) {
        let thread = &stop.input.thread;
        let command = &stop.keyword;
        let ts = timestamp_key(&stop.input.event.ts);
        let cutoff = self
            .stops
            .entry((thread.clone(), command.clone()))
            .or_insert(ts);
        *cutoff = (*cutoff).max(ts);
        if self.stops.len() > RECENT {
            let oldest = self
                .stops
                .iter()
                .min_by_key(|(_, ts)| **ts)
                .unwrap()
                .0
                .clone();
            self.stops.remove(&oldest);
        }
        let mut stopped = HashSet::new();
        for (id, job) in &mut self.states {
            if job.thread == *thread
                && job.keyword == *command
                && job.ts < ts
                && job.status.active()
            {
                job.status = Status::Cancelled;
                job.receipt = None;
                stopped.insert(id.clone());
            }
        }
        let answer = if stopped.is_empty() {
            format!("No pending {command} requests in this thread.")
        } else {
            format!("Stopping {command} requests in this thread.")
        };
        let receipt = self
            .sessions
            .for_thread(thread)
            .last()
            .map(|s| ReplyReceipt {
                session: s.session_id.clone(),
                author: None,
            });
        self.states.insert(
            stop.id.clone(),
            JobState::new(stop, ts, Status::Ready { answer }, receipt),
        );
        (self.remember(std::slice::from_ref(stop), true), stopped)
    }

    pub fn start(&mut self, id: &str) -> bool {
        let Some(job) = self.states.get_mut(id) else {
            return false;
        };
        if !matches!(job.status, Status::Queued) {
            return false;
        }
        job.status = Status::Running;
        true
    }

    pub fn fail(&mut self, id: &str, error: HookError) {
        if let Some(job) = self.states.get_mut(id)
            && matches!(job.status, Status::Running)
        {
            job.status = Status::Failed {
                keyword: job.keyword.clone(),
                error,
            };
        }
    }

    pub fn record(&mut self, id: &str, session: Session, reply: Option<Answer>) {
        let Some(job) = self.states.get_mut(id) else {
            return;
        };
        if !matches!(job.status, Status::Running) {
            return;
        }
        job.receipt = Some(ReplyReceipt {
            session: session.session_id.clone(),
            author: reply.as_ref().and_then(|r| r.author),
        });
        self.sessions.save(&job.thread, session);
        if let Some(reply) = reply {
            job.status = Status::Ready { answer: reply.text };
        }
    }

    pub fn claim(&mut self, id: &str) -> bool {
        let Some(job) = self.states.get_mut(id) else {
            return false;
        };
        if !matches!(job.status, Status::Ready { .. } | Status::Failed { .. }) {
            return false;
        }
        job.status = Status::Sending;
        job.claimed = Some(Instant::now());
        true
    }

    pub fn delivered(&mut self, id: &str, ts: &str) -> bool {
        let Some(job) = self.states.get_mut(id) else {
            return false;
        };
        if !matches!(job.status, Status::Sending) {
            return false;
        }
        if let Some(receipt) = job.receipt.take() {
            self.sessions.delivered(&job.thread, ts, receipt);
        }
        job.status = Status::Delivered;
        job.claimed = None;
        true
    }
}
