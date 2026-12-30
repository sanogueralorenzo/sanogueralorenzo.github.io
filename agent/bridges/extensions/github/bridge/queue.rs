use super::{Event, Kind, PullKey, Runner, api, session::SharedSession};
use crate::agent::{self, process};
use std::{
    collections::{HashMap, HashSet},
    sync::Arc,
};
use tokio::{sync::oneshot, task::JoinSet};

#[derive(Default)]
pub(super) struct Queue {
    pulls: HashMap<PullKey, Pull>,
    sessions: HashMap<(PullKey, agent::Command), SharedSession>,
    pub pending: usize,
    pub replies: u64,
    pub error: Option<String>,
}

#[derive(PartialEq, Eq, Hash, Copy, Clone)]
enum Publication {
    Review(u64),
    Timeline(u64),
    Inline(u64),
}
impl Event {
    fn publication(&self) -> Option<Publication> {
        Some(match &self.kind {
            Kind::Review { id } => Publication::Review(id.get()),
            Kind::Timeline(post) => Publication::Timeline(post.id?.get()),
            Kind::Inline(post) => Publication::Inline(post.id?.get()),
        })
    }
}

#[derive(Default)]
struct Pull {
    validating: Option<oneshot::Receiver<()>>,
    running: Option<oneshot::Receiver<()>>,
    pending: usize,
    publications: HashSet<Publication>,
    active: HashSet<(bool, i64)>,
}

pub(super) struct Pending {
    pub agents: Vec<(String, SharedSession)>,
    pub request: String,
    _finish: oneshot::Sender<()>,
}

#[derive(Default)]
pub(super) struct Batch {
    pub requests: HashMap<i64, Pending>,
    reactions: JoinSet<i64>,
}

impl Batch {
    pub fn accept(
        &mut self,
        runner: &Runner,
        event: &Event,
        comment: &api::Comment,
    ) -> Result<bool, String> {
        let Ok((routes, request)) = agent::route(
            &runner.commands,
            comment.body.as_deref().unwrap_or_default(),
        ) else {
            return Ok(false);
        };
        let id = comment.request_id()?;
        let mut queue = runner.queue.lock().unwrap();
        let thread = event.thread(comment);
        let agents: Vec<_> = routes
            .into_iter()
            .filter_map(|(keyword, command)| {
                let session = queue
                    .sessions
                    .entry((event.pull_key(), command.clone()))
                    .or_default();
                let handled = session.lock().unwrap().handled.contains(&(thread, id));
                (!handled).then(|| (keyword, session.clone()))
            })
            .collect();
        if agents.is_empty() {
            return Ok(false);
        }
        let pull = queue.pulls.get_mut(&event.pull_key()).unwrap();
        if !pull.active.insert((event.timeline(), id)) {
            return Ok(false);
        }
        let node = comment.node_id.clone();
        let (finish, finished) = oneshot::channel();
        self.reactions.spawn(async move {
            if let Some(node) = node {
                api::eyes(&node, finished).await;
            }
            id
        });
        self.requests.insert(
            id,
            Pending {
                agents,
                request: request.into(),
                _finish: finish,
            },
        );
        Ok(true)
    }
}

impl Queue {
    pub fn contains(&self, event: &Event) -> bool {
        event.publication().is_some_and(|id| {
            self.pulls
                .get(&event.pull_key())
                .is_some_and(|pull| pull.publications.contains(&id))
        })
    }
    pub fn submit(&mut self, runner: Arc<Runner>, event: Event) {
        self.pending += 1;
        let key = event.pull_key();
        let pull = self.pulls.entry(key.clone()).or_default();
        pull.pending += 1;
        if let Some(id) = event.publication() {
            pull.publications.insert(id);
        }
        let (validated, validating) = oneshot::channel();
        let (finished, running) = oneshot::channel();
        let prior_validation = pull.validating.replace(validating);
        let prior_run = pull.running.replace(running);
        tokio::spawn(async move {
            let mut batch = Batch::default();
            let work = async {
                if let Some(prior) = prior_validation {
                    let _ = prior.await;
                }
                let permit = runner.limit.acquire().await.unwrap();
                let accepted = runner.prepare(&event, &mut batch).await;
                if let Some(prior) = prior_run {
                    let _ = prior.await;
                }
                drop(validated);
                accepted.map(|history| (history, permit))
            };
            let prepared = tokio::select! {
                biased;
                _ = process::cancelled(&runner.cancel) => Err("GitHub queue stopped".into()),
                result = work => result,
            };
            let outcome = match prepared {
                Ok((history, _permit)) => runner.process(&event, history, &mut batch).await,
                Err(error) => Err(error),
            };
            drop(batch.requests);
            let comments = batch.reactions.join_all().await;
            let mut queue = runner.queue.lock().unwrap();
            let pull = queue.pulls.get_mut(&key).unwrap();
            for &id in &comments {
                pull.active.remove(&(event.timeline(), id));
            }
            if let Some(id) = event.publication() {
                pull.publications.remove(&id);
            }
            pull.pending -= 1;
            if pull.pending == 0 {
                queue.pulls.remove(&key);
            }
            queue.pending -= 1;
            if outcome.is_err() || !comments.is_empty() {
                queue.error = outcome.err();
            }
            drop(finished);
            runner.idle.notify_one();
        });
    }
}
