mod prompt;
mod reply;

use super::{Event, Kind, Runner, api, queue::Batch, session, worktree};
use crate::{agent::process::cancelled, git};
use std::{collections::HashSet, time::Duration};

struct Request<'a> {
    event: &'a Event,
    title: Option<&'a str>,
    worktree: &'a git::Worktree,
    comment: &'a api::Comment,
    history: &'a [api::Comment],
    request: &'a str,
    root: u64,
    session: session::SharedSession,
}

impl Runner {
    pub(super) async fn prepare(
        &self,
        event: &Event,
        batch: &mut Batch,
    ) -> Result<Vec<api::Comment>, String> {
        let viewer: api::User = api::get("user").await?;
        let endpoint = event.comment_endpoint();
        let is_review = matches!(event.kind, Kind::Review { .. });
        let summary = if let Kind::Review { id } = &event.kind {
            let Some(review) = api::published_review(event, id.get(), &viewer.login).await? else {
                return Ok(Vec::new());
            };
            review.summary(event, id.get())
        } else {
            None
        };
        for delay in [0, 2, 4] {
            if delay > 0 {
                tokio::time::sleep(Duration::from_secs(delay)).await;
            }
            let mut history = api::comments(&endpoint).await?;
            let mut requests = history
                .iter()
                .filter(|comment| event.matches(comment, &viewer.login))
                .peekable();
            if !is_review && requests.peek().is_none() {
                continue;
            }
            let mut threads = HashSet::new();
            for comment in requests {
                if batch.accept(self, event, comment)? {
                    threads.insert(event.thread(comment));
                    if !is_review {
                        break;
                    }
                }
            }
            if !is_review && threads.is_empty() {
                return Ok(Vec::new());
            }
            if !event.timeline() {
                history.retain(|comment| threads.contains(&event.thread(comment)));
            }
            if let Some(comment) = summary
                && batch.accept(self, event, &comment)?
            {
                history.push(comment);
            }
            return Ok(history);
        }
        Err(format!(
            "Could not verify the published GitHub comment on {}#{}",
            event.repo, event.pull
        ))
    }

    async fn workspace(&self, event: &Event) -> Result<(Option<String>, git::Worktree), String> {
        let pull: api::Pull = api::get(&event.pull_endpoint()).await?;
        let title = pull
            .title
            .as_deref()
            .map(str::trim)
            .filter(|title| !title.is_empty())
            .map(|title| format!("PR: {title}"));
        let worktree = worktree::prepare(
            &self.worktrees,
            &self.repos[&event.repo],
            event,
            &pull.head.sha,
        )
        .await?;
        Ok((title, worktree))
    }

    pub(super) async fn process(
        &self,
        event: &Event,
        history: Vec<api::Comment>,
        batch: &mut Batch,
    ) -> Result<(), String> {
        if batch.requests.is_empty() {
            return Ok(());
        }
        let (title, worktree) = tokio::select! {
            _ = cancelled(&self.cancel) => return Err("GitHub queue stopped".into()),
            result = self.workspace(event) => result?,
        };
        let mut outcome = Ok(());
        for comment in &history {
            if batch.requests.is_empty() {
                break;
            }
            let Some(pending) = batch.requests.remove(&comment.request_id()?) else {
                continue;
            };
            let timeline = if comment.summary {
                Some(tokio::select! {
                    _=cancelled(&self.cancel)=>return Err("GitHub queue stopped".into()),
                    result=async {api::comments(&event.timeline_endpoint()).await}=>result?,
                })
            } else {
                None
            };
            for (keyword, session) in pending.agents {
                let job = Request {
                    event,
                    title: title.as_deref(),
                    worktree: &worktree,
                    comment,
                    history: timeline.as_deref().unwrap_or(&history),
                    request: &pending.request,
                    root: event.thread(comment),
                    session,
                };
                if let Err(error) = job.reply(self, &keyword).await {
                    outcome = Err(error);
                }
            }
        }
        outcome
    }
}
