use super::{
    Codex,
    rpc::{Page, Rejected},
};
use crate::turn::{Session, Turn};
use anyhow::{Result, ensure};
use serde::Deserialize;
use serde_json::json;
use std::{collections::HashSet, path::Path, sync::Arc};

#[derive(Default, Deserialize)]
struct GlobalState {
    #[serde(rename = "pinned-thread-ids", default)]
    pinned: HashSet<String>,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct Status {
    #[serde(rename = "type")]
    kind: String,
    active_flags: Option<Vec<String>>,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct Summary {
    id: String,
    name: Option<String>,
    preview: Option<String>,
    ephemeral: Option<bool>,
    cwd: Option<String>,
    updated_at: Option<u64>,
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
        #[serde(default)]
        id: String,
        text: String,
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
    pub async fn list(self: &Arc<Self>, find: Option<&str>) -> Result<Vec<Session>> {
        let mut params = json!({"sortKey":"updated_at","currentAccountOnly":true,"sourceKinds":["cli","vscode","appServer","exec"]});
        if let Some(id) = find {
            params["limit"] = json!(1);
            params["includedThreadIds"] = json!([id]);
        } else {
            params["limit"] = json!(100);
            params["useStateDbOnly"] = json!(true);
        }
        let state: GlobalState = tokio::fs::read(self.home.join(".codex-global-state.json"))
            .await
            .ok()
            .and_then(|s| serde_json::from_slice(&s).ok())
            .unwrap_or_default();
        let mut sessions = vec![];
        loop {
            let page: Page<Summary> = self.request("thread/list", params.clone()).await?;
            sessions.reserve(page.data.len());
            for t in page.data {
                let preview = t.preview.unwrap_or_default();
                if t.ephemeral == Some(true) || preview.starts_with("<realtime_delegation>") {
                    continue;
                }
                let busy = t.status.as_ref().is_some_and(|s| s.kind == "active");
                let waiting = busy
                    && t.status.and_then(|s| s.active_flags).is_some_and(|flags| {
                        flags.iter().any(|v| {
                            matches!(v.as_str(), "waitingOnApproval" | "waitingOnUserInput")
                        })
                    });
                let title = t
                    .name
                    .filter(|s| !s.is_empty())
                    .or_else(|| (!preview.is_empty()).then_some(preview))
                    .unwrap_or_else(|| "Untitled thread".into());
                sessions.push(Session {
                    key: format!("{}:{}", self.name, t.id),
                    title,
                    busy,
                    waiting,
                    pinned: state.pinned.contains(&t.id),
                    cwd: t.cwd.unwrap_or_default(),
                    updated: t.updated_at.unwrap_or_default() * 1000,
                });
            }
            let Some(cursor) = page.next_cursor.filter(|c| find.is_none() && !c.is_empty()) else {
                return Ok(sessions);
            };
            params["cursor"] = cursor.into();
        }
    }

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
        let (part, answer) = t
            .items
            .into_iter()
            .rev()
            .find_map(|item| match item {
                Item::AgentMessage { id, text } => Some((id, text)),
                _ => None,
            })
            .unwrap_or_default();
        Ok(Some(Turn {
            id: t.id,
            question,
            steers,
            part,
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
            "This session is working in another window."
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
                anyhow::bail!(
                    "Another Codex client owns this thread. Go back to send a separate request."
                )
            }
            Err(e) => Err(e),
        }
    }
}

pub(super) fn message(content: &[Part]) -> String {
    super::messages::message(content.iter().filter_map(|p| p.text.as_deref()))
}
