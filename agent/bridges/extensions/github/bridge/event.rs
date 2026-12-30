use super::api;
use crate::{
    agent::{self, Commands},
    server::{ApiResult, fail},
};
use regex::Regex;
use serde::Deserialize;
use std::{num::NonZeroU64, sync::LazyLock};

#[derive(Deserialize)]
pub(super) struct Event {
    pub repo: String,
    pub pull: NonZeroU64,
    #[serde(flatten)]
    pub kind: Kind,
}

#[derive(Deserialize)]
#[serde(tag = "kind", rename_all = "snake_case", deny_unknown_fields)]
pub(super) enum Kind {
    Timeline(Comment),
    Inline(Comment),
    Review { id: NonZeroU64 },
}

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
pub(super) struct Comment {
    pub id: Option<NonZeroU64>,
    pub text: String,
    pub since: String,
}

impl Event {
    pub fn is_request(&self, commands: &Commands) -> ApiResult<bool> {
        if let Kind::Timeline(comment) | Kind::Inline(comment) = &self.kind {
            if agent::route(commands, &comment.text).is_err() {
                return Ok(false);
            }
            static SINCE: LazyLock<Regex> = LazyLock::new(|| {
                Regex::new(r"\A[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z\z").unwrap()
            });
            if !SINCE.is_match(&comment.since) {
                return Err(fail("Invalid GitHub event time"));
            }
        }
        Ok(true)
    }

    pub fn pull_key(&self) -> PullKey {
        (self.repo.clone(), self.pull)
    }

    pub fn pull_endpoint(&self) -> String {
        format!("repos/{}/pulls/{}", self.repo, self.pull)
    }

    pub fn timeline(&self) -> bool {
        matches!(self.kind, Kind::Timeline(_))
    }

    pub fn timeline_endpoint(&self) -> String {
        format!("repos/{}/issues/{}/comments", self.repo, self.pull)
    }

    pub fn comment_endpoint(&self) -> String {
        if self.timeline() {
            self.timeline_endpoint()
        } else {
            format!("{}/comments", self.pull_endpoint())
        }
    }

    pub fn thread(&self, comment: &api::Comment) -> u64 {
        if self.timeline() || comment.summary {
            0
        } else {
            comment.in_reply_to_id.unwrap_or(comment.id)
        }
    }

    pub fn matches(&self, comment: &api::Comment, viewer: &str) -> bool {
        if comment
            .user
            .as_ref()
            .is_none_or(|user| user.login != viewer)
        {
            return false;
        }
        match &self.kind {
            Kind::Review { id } => comment.pull_request_review_id == Some(id.get()),
            Kind::Timeline(post) | Kind::Inline(post) => {
                comment.updated_at > post.since
                    && post.id.map_or_else(
                        || comment.created_at >= post.since,
                        |id| comment.id == id.get(),
                    )
                    && comment.body.as_deref().is_some_and(|body| {
                        body.trim_end().lines().eq(post.text.trim_end().lines())
                    })
            }
        }
    }
}

pub(super) type PullKey = (String, NonZeroU64);
