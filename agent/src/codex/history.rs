use super::{
    Codex,
    read::ReadState,
    rpc::{Page, Rejected},
    tools::{Action, Change},
};
use crate::turn::{Image, ModelSettings, Session, Turn, progress::commentary};
use anyhow::{Result, ensure};
use serde::Deserialize;
use serde_json::json;
use std::{collections::HashMap, path::Path, sync::Arc};

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
pub(super) struct Kind {
    #[serde(rename = "type")]
    pub(super) kind: String,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct Summary {
    id: String,
    status: Option<Kind>,
}

#[derive(Deserialize)]
struct ThreadReply {
    thread: Summary,
    #[serde(flatten)]
    settings: ModelSettings,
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
pub(super) enum Body {
    UserMessage {
        #[serde(rename = "clientId")]
        client_id: Option<String>,
        #[serde(rename = "startedAtMs")]
        started: Option<u64>,
        content: Vec<Part>,
    },
    CommandExecution {
        #[serde(rename = "commandActions", default)]
        actions: Vec<Action>,
    },
    FileChange {
        changes: Vec<Change>,
    },
    #[serde(alias = "dynamicToolCall")]
    McpToolCall {
        #[serde(alias = "namespace")]
        server: Option<String>,
        tool: String,
        #[serde(default)]
        arguments: serde_json::Value,
    },
    CollabAgentToolCall {
        tool: String,
    },
    WebSearch,
    ImageView,
    Sleep,
    ImageGeneration {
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
pub(super) struct Item {
    #[serde(default)]
    pub id: String,
    #[serde(flatten)]
    pub body: Body,
}

#[derive(Deserialize)]
struct Metadata {
    record: Kind,
}

#[derive(Deserialize)]
struct History {
    id: String,
    #[serde(rename = "startedAt")]
    started: Option<u64>,
    #[serde(rename = "durationMs")]
    duration_ms: Option<u64>,
    metadata: Option<Page<Metadata>>,
    status: String,
    error: Option<Failure>,
    items: Vec<Item>,
}

#[derive(Deserialize)]
struct SavedItem {
    item: Item,
}

impl Turn {
    pub(super) fn append(&mut self, Item { id, body }: Item) {
        if !self.running_tools.remove(&id)
            && let Some(update) = body.tool()
        {
            self.progress.push(update);
        }
        match body {
            Body::UserMessage {
                content,
                client_id,
                started,
            } => {
                if self.question.is_empty() {
                    self.question = message(&content);
                    self.client_id = client_id;
                    if let Some(ms) = started {
                        self.created = ms;
                    }
                } else if !self.local {
                    let text = message(&content);
                    if !text.is_empty() {
                        self.steers.push(text);
                    }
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
            Body::AgentMessage { text, phase } => {
                if phase.as_deref() != Some("commentary") {
                    self.answer = text;
                } else {
                    commentary(&mut self.progress, text);
                }
            }
            Body::ImageGeneration { status } if status == "completed" => self.images.push(Image {
                item: id,
                index: 0,
                generated: true,
            }),
            _ => {}
        }
    }
}

impl From<History> for Turn {
    fn from(t: History) -> Self {
        let mut turn = Turn {
            id: t.id,
            created: t.started.unwrap_or_default() * 1000,
            duration_ms: t.duration_ms,
            saved_progress: t.metadata.map_or(0, |page| {
                page.data
                    .iter()
                    .filter(|item| {
                        matches!(
                            item.record.kind.as_str(),
                            "commentary"
                                | "command"
                                | "fileEdits"
                                | "mcpToolCall"
                                | "agent"
                                | "generatedImage"
                                | "webSearch"
                                | "toolCard"
                        )
                    })
                    .count()
            }),
            busy: t.status == "inProgress",
            stopped: t.status == "interrupted",
            error: t.error.map(|e| e.message).unwrap_or_default(),
            interruptible: true,
            ..Default::default()
        };
        for item in t.items {
            turn.append(item);
        }
        turn
    }
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct Listed {
    status: Option<Kind>,
    name: Option<String>,
    preview: String,
    id: String,
    cwd: String,
    updated_at: u64,
    parent_thread_id: Option<String>,
    path: Option<std::path::PathBuf>,
    #[serde(flatten)]
    settings: ModelSettings,
}

impl Listed {
    fn session(self, provider: &str, state: Option<ReadState>) -> Session {
        let title = self
            .name
            .unwrap_or_else(|| crate::voice::prompt(self.preview));
        Session {
            key: format!("{provider}:{}", self.id),
            title: crate::turn::title(&title),
            cwd: self.cwd,
            settings: self.settings,
            updated: self.updated_at * 1000 + 999,
            busy: self.status.is_some_and(|s| s.kind == "active"),
            unread: state.and_then(ReadState::unread),
            ..Default::default()
        }
    }
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct Read<T> {
    thread: T,
    read_state: Option<ReadState>,
}

impl Codex {
    async fn read_thread<T: serde::de::DeserializeOwned>(
        self: &Arc<Self>,
        id: &str,
    ) -> Result<Read<T>> {
        self.request("thread/read", json!({"threadId":id,"includeTurns":false}))
            .await
    }

    pub(super) async fn thread<T: serde::de::DeserializeOwned>(
        self: &Arc<Self>,
        id: &str,
    ) -> Result<T> {
        Ok(self.read_thread(id).await?.thread)
    }

    pub async fn session(self: &Arc<Self>, id: &str) -> Result<Session> {
        let reply: Read<Listed> = self.read_thread(id).await?;
        ensure!(
            reply.thread.parent_thread_id.is_none()
                && !reply
                    .thread
                    .path
                    .as_ref()
                    .is_some_and(|p| p.starts_with(self.home.join("archived_sessions"))),
            "Conversation unavailable."
        );
        Ok(reply.thread.session(&self.name, reply.read_state))
    }

    pub async fn directory(
        self: &Arc<Self>,
        section: Option<&str>,
        since: u64,
        archived: bool,
    ) -> Result<Vec<Session>> {
        let mut cursor = None;
        let mut sessions = vec![];
        loop {
            let (page, next) = self
                .sessions(cursor.as_deref(), 100, section, None, archived)
                .await?;
            let done = page.last().is_some_and(|s| s.updated <= since);
            sessions.extend(page.into_iter().filter(|s| s.updated > since));
            let Some(next) = next.filter(|c| !c.is_empty() && !done) else {
                return Ok(sessions);
            };
            ensure!(
                cursor.as_ref() != Some(&next),
                "Could not load older chats."
            );
            cursor = Some(next);
        }
    }

    pub async fn sessions(
        self: &Arc<Self>,
        cursor: Option<&str>,
        limit: usize,
        section: Option<&str>,
        cwd: Option<&Path>,
        archived: bool,
    ) -> Result<(Vec<Session>, Option<String>)> {
        let mut query = json!({
            "cursor":cursor, "limit":limit, "sortKey":"updated_at", "sortDirection":"desc",
            "modelProviders":[], "sourceKinds":["cli","vscode","appServer","exec","unknown"],
            "useStateDbOnly":true, "archived":archived
        });
        if let Some(cwd) = cwd {
            query["cwd"] = json!(cwd);
        }
        if let Some(section) = section {
            query["sectionId"] = json!(section);
            query["sortKey"] = json!("section_position");
            query["sortDirection"] = json!("asc");
        }
        #[derive(Deserialize)]
        #[serde(rename_all = "camelCase")]
        struct Threads {
            data: Vec<Listed>,
            read_states: Option<HashMap<String, ReadState>>,
            next_cursor: Option<String>,
        }
        let page: Threads = self.request("thread/list", query).await?;
        let mut states = page.read_states.unwrap_or_default();
        let sessions = page
            .data
            .into_iter()
            .filter(|t| t.parent_thread_id.is_none())
            .map(|t| {
                let state = states.remove(&t.id);
                t.session(&self.name, state)
            })
            .collect();
        Ok((sessions, page.next_cursor))
    }

    pub async fn turns(
        self: &Arc<Self>,
        id: &str,
        cursor: Option<&str>,
        limit: usize,
    ) -> Result<(Vec<Turn>, Option<String>)> {
        let history:Page<History>=self.request("thread/turns/list",json!({
            "threadId":id,"limit":limit,"cursor":cursor,"itemsView":"summary","deferImages":true,"sortDirection":"desc"
        })).await?;
        Ok((
            history.data.into_iter().map(Turn::from).collect(),
            history.next_cursor,
        ))
    }

    pub async fn read(self: &Arc<Self>, id: &str) -> Result<Option<Turn>> {
        Ok(self.turns(id, None, 1).await?.0.pop())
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
            !turn.question.is_empty()
                || !turn.answer.is_empty()
                || !turn.images.is_empty()
                || !turn.progress.is_empty(),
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

    pub async fn start(self: &Arc<Self>, cwd: &Path) -> Result<(String, ModelSettings)> {
        let reply: ThreadReply = self
            .request("thread/start", json!({"cwd":cwd,"ephemeral":false}))
            .await?;
        Ok((reply.thread.id, reply.settings))
    }

    pub async fn resume(self: &Arc<Self>, id: &str) -> Result<ModelSettings> {
        let (active, settings) = self.reattach(id).await?;
        ensure!(!active, "This request is active in another window.");
        Ok(settings)
    }

    pub async fn reattach(self: &Arc<Self>, id: &str) -> Result<(bool, ModelSettings)> {
        match self
            .request::<ThreadReply>("thread/resume", json!({"threadId":id,"excludeTurns":true}))
            .await
        {
            Ok(r) => Ok((
                r.thread.status.is_some_and(|s| s.kind == "active"),
                r.settings,
            )),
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
