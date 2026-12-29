use super::config::Event;
use crate::agent::{Command, errors::HookError};
use serde::Serialize;
use sha2::{Digest, Sha256};
use std::{
    collections::{HashMap, HashSet, VecDeque},
    path::{Path, PathBuf},
    sync::Arc,
    time::{Duration, Instant},
};

pub(super) fn timestamp_key(ts: &str) -> [u8; 21] {
    let (seconds, fraction) = ts.split_once('.').unwrap();
    let mut key = [b'0'; 21];
    key[15 - seconds.len()..15].copy_from_slice(seconds.as_bytes());
    key[15..15 + fraction.len()].copy_from_slice(fraction.as_bytes());
    key
}

pub struct Request {
    pub event: Event,
    pub thread: String,
    pub project: Option<PathBuf>,
}
#[derive(Clone)]
pub struct Session {
    pub command: Command,
    pub workspace: PathBuf,
    pub session_id: String,
    pub context_ts: String,
    pub answered: bool,
}
pub struct Job {
    pub id: String,
    pub keyword: String,
    pub input: Arc<Request>,
}
#[derive(Clone, Serialize)]
pub struct ReplyTarget {
    pub channel: String,
    pub ts: String,
    pub thread_ts: String,
}
#[derive(Clone, Serialize)]
pub struct Submission {
    pub id: String,
    pub jobs: Vec<String>,
    pub event: ReplyTarget,
    pub stop: bool,
    pub pending: bool,
}
#[derive(Clone)]
pub struct ReplyReceipt {
    pub session: String,
    pub author: Option<String>,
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

struct Record {
    team: String,
    user: String,
    submission: Submission,
}

#[derive(Default)]
pub struct Storage {
    sessions: HashMap<String, Vec<Session>>,
    submissions: VecDeque<Record>,
    jobs: HashMap<String, JobState>,
    replies: VecDeque<(String, String, ReplyReceipt)>,
    stops: HashMap<(String, String), [u8; 21]>,
}

const RECENT: usize = 512;

impl Storage {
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

    pub fn pending_project_switch(&self, thread: &str, workspace: &Path) -> bool {
        self.jobs.values().any(|j| {
            j.thread == thread
                && matches!(j.status, Status::Queued | Status::Running)
                && j.project.as_deref().is_some_and(|p| p != workspace)
        })
    }

    pub fn sessions(&self, thread: &str) -> &[Session] {
        self.sessions
            .get(thread)
            .map(Vec::as_slice)
            .unwrap_or_default()
    }

    pub fn reply_receipts(&self, thread: &str) -> HashMap<String, ReplyReceipt> {
        self.replies
            .iter()
            .filter(|(key, _, _)| key == thread)
            .map(|(_, ts, r)| (ts.clone(), r.clone()))
            .collect()
    }

    pub fn status(&self, job: &str) -> Option<Status> {
        self.jobs.get(job).map(|j| j.status.clone())
    }

    pub fn clean_reaction(&mut self, id: &str) -> bool {
        let Some(record) = self.submissions.iter_mut().find(|r| r.submission.id == id) else {
            return false;
        };
        if record
            .submission
            .jobs
            .iter()
            .any(|id| self.jobs[id].status.active())
        {
            return false;
        }
        record.submission.pending = false;
        true
    }

    fn remember(&mut self, event: &Event, submission: &Submission) {
        while self.submissions.len() >= RECENT
            && let Some(index) = self.submissions.iter().position(|r| {
                r.submission.jobs.iter().all(|id| {
                    let job = &self.jobs[id];
                    !job.status.active()
                        && job
                            .claimed
                            .is_none_or(|t| t.elapsed() >= Duration::from_secs(60))
                })
            })
        {
            for id in self.submissions.remove(index).unwrap().submission.jobs {
                self.jobs.remove(&id);
            }
        }
        self.submissions.push_back(Record {
            team: event.team.clone(),
            user: event.user.clone(),
            submission: submission.clone(),
        });
    }

    pub fn admit(
        &mut self,
        submission: &mut Submission,
        mut jobs: Vec<Job>,
    ) -> Result<Vec<Job>, String> {
        let input = jobs[0].input.clone();
        let ts = timestamp_key(&input.event.ts);
        let mut count = self.jobs.values().filter(|j| j.status.active()).count();
        let mut states = Vec::new();
        for job in &jobs {
            let cancelled = self
                .stops
                .get(&(input.thread.clone(), job.keyword.clone()))
                .is_some_and(|stop| *stop > ts);
            if !cancelled {
                count += 1;
                if count > 100 {
                    return Err("Command queue is full".into());
                }
            }
            states.push((
                job.id.clone(),
                JobState {
                    thread: input.thread.clone(),
                    ts,
                    keyword: job.keyword.clone(),
                    project: input.project.clone(),
                    status: if cancelled {
                        Status::Cancelled
                    } else {
                        Status::Queued
                    },
                    receipt: None,
                    claimed: None,
                },
            ));
        }
        self.jobs.extend(states);
        jobs.retain(|job| matches!(self.jobs[&job.id].status, Status::Queued));
        submission.pending = !jobs.is_empty();
        self.remember(&input.event, submission);
        Ok(jobs)
    }

    pub fn stop(&mut self, submission: &Submission, stop: &Job) -> HashSet<String> {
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
        for (id, job) in &mut self.jobs {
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
        let receipt = self.sessions(thread).last().map(|s| ReplyReceipt {
            session: s.session_id.clone(),
            author: None,
        });
        self.jobs.insert(
            stop.id.clone(),
            JobState {
                thread: thread.clone(),
                ts,
                keyword: command.clone(),
                project: None,
                status: Status::Ready { answer },
                receipt,
                claimed: None,
            },
        );
        self.remember(&stop.input.event, submission);
        stopped
    }

    pub fn start(&mut self, id: &str) -> bool {
        let Some(job) = self.jobs.get_mut(id) else {
            return false;
        };
        if !matches!(job.status, Status::Queued) {
            return false;
        }
        job.status = Status::Running;
        true
    }

    pub fn fail(&mut self, id: &str, error: HookError) {
        if let Some(job) = self.jobs.get_mut(id)
            && matches!(job.status, Status::Running)
        {
            job.status = Status::Failed {
                keyword: job.keyword.clone(),
                error,
            };
        }
    }

    pub fn checkpoint(&mut self, id: &str, session: Session) {
        let Some(job) = self.jobs.get_mut(id) else {
            return;
        };
        if !matches!(job.status, Status::Running) {
            return;
        }
        let sessions = self.sessions.entry(job.thread.clone()).or_default();
        sessions.retain(|s| s.command != session.command || s.workspace != session.workspace);
        job.receipt = Some(ReplyReceipt {
            session: session.session_id.clone(),
            author: None,
        });
        sessions.push(session);
    }

    pub fn complete(&mut self, id: &str, session: Session, answer: String, author: Option<&str>) {
        self.checkpoint(id, session);
        if let Some(job) = self.jobs.get_mut(id)
            && matches!(job.status, Status::Running)
        {
            job.receipt.as_mut().unwrap().author = author.map(str::to_owned);
            job.status = Status::Ready { answer };
        }
    }

    pub fn claim(&mut self, id: &str) -> bool {
        let Some(job) = self.jobs.get_mut(id) else {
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
        let Some(job) = self.jobs.get_mut(id) else {
            return false;
        };
        if !matches!(job.status, Status::Sending) {
            return false;
        }
        if let Some(receipt) = job.receipt.take() {
            self.replies
                .push_back((job.thread.clone(), ts.to_owned(), receipt));
            if self.replies.len() > RECENT {
                self.replies.pop_front();
            }
        }
        job.status = Status::Delivered;
        job.claimed = None;
        true
    }
}
pub fn thread_key(event: &Event) -> String {
    serde_json::to_string(&[&event.team, &event.user, &event.channel, &event.thread_ts]).unwrap()
}
pub fn job_id(event: &Event) -> String {
    let key = serde_json::to_vec(&[&event.team, &event.user, &event.channel, &event.ts]).unwrap();
    format!("{:x}", Sha256::digest(key))
}
pub fn paired_job_id(id: &str, keyword: &str) -> String {
    let hash = Sha256::new()
        .chain_update(id)
        .chain_update(":")
        .chain_update(keyword)
        .finalize();
    format!("{hash:x}")
}
