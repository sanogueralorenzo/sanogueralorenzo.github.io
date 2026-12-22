use super::{Event, PullKey, Runner, api, session};
use crate::agent::{self, process};
use serde_json::json;
use std::{
    collections::{HashMap, HashSet},
    sync::Arc,
};
use tokio::{sync::oneshot, task::JoinSet};

#[derive(Default)]
pub(super) struct Queue {
    pulls: HashMap<PullKey, Pull>,
    pub pending: usize,
    pub replies: u64,
    pub error: Option<String>,
}

#[derive(Default)]
struct Pull {
    validating: Option<oneshot::Receiver<()>>,
    running: Option<oneshot::Receiver<()>>,
    pending: usize,
    active: HashSet<(bool, u64)>,
}

pub(super) struct Pending {
    pub agents: Vec<(String, String)>,
    pub request: String,
    _finish: oneshot::Sender<()>,
}

#[derive(Default)]
pub(super) struct Batch {
    pub requests: HashMap<u64, Pending>,
    reactions: JoinSet<u64>,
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
        let id = comment.id;
        let mut agents = Vec::new();
        for (keyword, command) in routes {
            let key = json!([event.repo, event.pull, command]).to_string();
            if !session::handled(&runner.db.lock().unwrap(), &key, event.thread(comment), id)
                .map_err(|_| "Cannot check GitHub request")?
            {
                agents.push((keyword, key));
            }
        }
        if agents.is_empty() {
            return Ok(false);
        }
        let mut queue = runner.queue.lock().unwrap();
        let pull = queue.pulls.get_mut(&event.pull_key()).unwrap();
        if !pull.active.insert((event.timeline(), id)) {
            return Ok(false);
        }
        let kind = if event.timeline() { "issues" } else { "pulls" };
        let endpoint = format!("repos/{}/{kind}/comments/{id}/reactions", event.repo);
        let (finish, finished) = oneshot::channel();
        self.reactions.spawn(async move {
            api::eyes(endpoint, finished).await;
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
    pub fn submit(&mut self, runner: Arc<Runner>, event: Event) {
        self.pending += 1;
        let key = event.pull_key();
        let pull = self.pulls.entry(key.clone()).or_default();
        pull.pending += 1;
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
                let accepted = runner.prepare(&event, &mut batch).await;
                drop(validated);
                if let Some(prior) = prior_run {
                    let _ = prior.await;
                }
                runner.process(&event, accepted?, &mut batch).await
            };
            let outcome = tokio::select! {
                biased;
                _ = process::cancelled(&runner.cancel) => Err("GitHub queue stopped".into()),
                result = work => result,
            };
            drop(batch.requests);
            let comments = batch.reactions.join_all().await;
            let mut queue = runner.queue.lock().unwrap();
            let pull = queue.pulls.get_mut(&key).unwrap();
            for id in comments {
                pull.active.remove(&(event.timeline(), id));
            }
            pull.pending -= 1;
            if pull.pending == 0 {
                queue.pulls.remove(&key);
            }
            queue.pending -= 1;
            queue.error = outcome.err();
            drop(finished);
            runner.idle.notify_one();
        });
    }
}
