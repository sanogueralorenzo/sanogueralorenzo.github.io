use super::{
    Codex,
    rpc::{Page, Rejected},
};
use crate::turn::{Image, Turn};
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
    #[serde(rename = "type")]
    kind: String,
    text: Option<String>,
}

#[derive(Deserialize)]
#[serde(tag = "type", rename_all = "camelCase")]
pub(super) enum Item {
    UserMessage {
        id: String,
        content: Vec<Part>,
    },
    ImageGeneration {
        id: String,
        status: String,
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

#[derive(Deserialize)]
struct SavedItem {
    item: Item,
}

impl Turn {
    pub(super) fn append(&mut self, item: Item) {
        match item {
            Item::UserMessage { id, content } => {
                if self.question.is_empty() {
                    self.question = message(&content);
                } else if !self.local {
                    self.steers.push(message(&content));
                }
                for (index, part) in content.iter().enumerate() {
                    if part.kind == "image" {
                        self.images.push(Image {
                            item: id.clone(),
                            index,
                            generated: false,
                        });
                    }
                }
            }
            Item::AgentMessage { text, phase } if phase.as_deref() != Some("commentary") => {
                self.answer = text
            }
            Item::ImageGeneration { id, status } if status == "completed" => {
                self.images.push(Image {
                    item: id,
                    index: 0,
                    generated: true,
                })
            }
            _ => {}
        }
    }
}

impl Codex {
    pub async fn read(self: &Arc<Self>, id: &str) -> Result<Option<Turn>> {
        let history: Page<History> = self
            .request(
                "thread/turns/list",
                json!({"threadId":id,"limit":1,"itemsView":"summary","deferImages":true,"sortDirection":"desc"}),
            )
            .await?;
        let Some(t) = history.data.into_iter().next() else {
            return Ok(None);
        };
        let mut turn = Turn {
            id: t.id,
            busy: t.status == "inProgress",
            stopped: t.status == "interrupted",
            error: t.error.map(|e| e.message).unwrap_or_default(),
            interruptible: true,
            ..Default::default()
        };
        for item in t.items {
            turn.append(item);
        }
        Ok(Some(turn))
    }

    pub async fn exchange(self: &Arc<Self>, id: &str, turn_id: &str) -> Result<Turn> {
        let mut query = json!({"threadId":id,"turnId":turn_id,"limit":100,"deferImages":true,
            "deferOutput":{"commandExecution":true,"mcpToolCall":true}});
        let mut turn = Turn::default();
        loop {
            let page: Page<SavedItem> = self.request("thread/items/list", query.clone()).await?;
            for saved in page.data {
                turn.append(saved.item);
            }
            let Some(next) = page.next_cursor.filter(|s| !s.is_empty()) else {
                break;
            };
            query["cursor"] = next.into();
        }
        ensure!(
            !turn.question.is_empty() || !turn.answer.is_empty() || !turn.images.is_empty(),
            "Missing turn."
        );
        Ok(turn)
    }

    pub async fn image(self: &Arc<Self>, id: &str, turn: &str, image: &Image) -> Result<String> {
        #[derive(Deserialize)]
        #[serde(untagged)]
        enum Data {
            Upload { url: String },
            Generated { result: String },
        }
        let data: Data = self
            .request(
                "thread/images/read",
                json!({"threadId":id,"turnId":turn,"itemId":image.item,"index":image.index}),
            )
            .await?;
        Ok(match data {
            Data::Upload { url } => url,
            Data::Generated { result } => format!("data:image/png;base64,{result}"),
        })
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

fn message(content: &[Part]) -> String {
    super::messages::message(content.iter().filter_map(|p| p.text.as_deref()))
}
