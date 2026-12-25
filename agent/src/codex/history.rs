use super::{
    Codex,
    rpc::{Page, Rejected},
};
use crate::turn::Turn;
use anyhow::{Result, ensure};
use serde::Deserialize;
use serde_json::json;
use std::{path::Path, sync::Arc};

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct Status {
    #[serde(rename = "type")]
    kind: String,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct Summary {
    id: String,
    status: Option<Status>,
}

#[derive(Deserialize)]
struct ThreadReply {
    thread: Summary,
}

#[derive(Deserialize)]
pub(super) struct Failure {
    pub message: String,
}

#[derive(Deserialize)]
pub(super) struct Part {
    text: Option<String>,
}

#[derive(Deserialize)]
#[serde(tag = "type", rename_all = "camelCase")]
pub(super) enum Item {
    UserMessage {
        content: Vec<Part>,
    },
    AgentMessage {
        text: String,
        phase: Option<String>,
    },
    #[serde(other)]
    Other,
}

#[derive(Deserialize)]
struct History {
    id: String,
    status: String,
    error: Option<Failure>,
    items: Vec<Item>,
}

impl Codex {
    pub async fn read(self: &Arc<Self>, id: &str) -> Result<Option<Turn>> {
        let history: Page<History> = self
            .request(
                "thread/turns/list",
                json!({"threadId":id,"limit":1,"itemsView":"full","sortDirection":"desc"}),
            )
            .await?;
        let Some(t) = history.data.into_iter().next() else {
            return Ok(None);
        };
        let mut prompts = t.items.iter().filter_map(|item| match item {
            Item::UserMessage { content } => Some(message(content)),
            _ => None,
        });
        let question = prompts.next().unwrap_or_default();
        let steers = prompts.collect();
        let answer = t
            .items
            .into_iter()
            .rev()
            .find_map(|item| match item {
                Item::AgentMessage { text, phase } if phase.as_deref() != Some("commentary") => {
                    Some(text)
                }
                _ => None,
            })
            .unwrap_or_default();
        Ok(Some(Turn {
            id: t.id,
            question,
            steers,
            answer,
            busy: t.status == "inProgress",
            stopped: t.status == "interrupted",
            error: t.error.map(|e| e.message).unwrap_or_default(),
            interruptible: true,
            ..Default::default()
        }))
    }

    pub async fn start(self: &Arc<Self>, cwd: &Path) -> Result<String> {
        let reply: ThreadReply = self
            .request("thread/start", json!({"cwd":cwd,"ephemeral":false}))
            .await?;
        Ok(reply.thread.id)
    }

    pub async fn resume(self: &Arc<Self>, id: &str) -> Result<()> {
        ensure!(
            !self.reattach(id).await?,
            "This request is active in another window."
        );
        Ok(())
    }

    pub async fn reattach(self: &Arc<Self>, id: &str) -> Result<bool> {
        match self
            .request::<ThreadReply>("thread/resume", json!({"threadId":id,"excludeTurns":true}))
            .await
        {
            Ok(r) => Ok(r.thread.status.is_some_and(|s| s.kind == "active")),
            Err(e)
                if e.downcast_ref::<Rejected>().is_some_and(|r| {
                    r.code == -32600 && r.message.contains("already has an active writer")
                }) =>
            {
                anyhow::bail!("Codex is working on this elsewhere. Send a new request.")
            }
            Err(e) => Err(e),
        }
    }
}

pub(super) fn message(content: &[Part]) -> String {
    super::messages::message(content.iter().filter_map(|p| p.text.as_deref()))
}
