use super::{
    Codex,
    rpc::{Page, Rejected},
};
use crate::delivery::{Action, Input};
use anyhow::{Result, bail, ensure};
use serde::{Deserialize, Serialize};
use serde_json::{Value, json};
use std::sync::Arc;

#[derive(Deserialize)]
struct Started {
    turn: TurnId,
}

#[derive(Deserialize)]
struct TurnId {
    id: String,
}

#[derive(Deserialize)]
struct Deleted {
    deleted: bool,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct Submission {
    id: String,
    input: Vec<Value>,
    client_user_message_id: Option<String>,
    responsesapi_client_metadata: Option<Value>,
}

#[derive(Clone, PartialEq, Serialize)]
pub struct Queued {
    id: String,
    text: String,
    editable: bool,
}

pub fn message<'a>(parts: impl Iterator<Item = &'a str>) -> String {
    let text = parts
        .filter(|s| !s.is_empty())
        .collect::<Vec<_>>()
        .join(" ");
    if text.is_empty() {
        "[Attachment]".into()
    } else {
        text
    }
}

pub fn submission(id: &str, client_id: String, prompt: &str, image: Option<String>) -> Value {
    let mut input = vec![json!({"type":"text","text":prompt,"text_elements":[]})];
    if let Some(url) = image {
        let mut image = json!({"type":"image"});
        image["url"] = url.into();
        input.push(image);
    }
    let mut params = json!({"threadId":id,"clientUserMessageId":client_id});
    params["input"] = Value::Array(input);
    params
}

impl Submission {
    fn view(&self) -> Queued {
        let text = message(self.input.iter().filter_map(|p| p["text"].as_str()));
        let mut parts = self.input.iter().filter(|p| p["type"] == "text");
        let editable = parts
            .next()
            .is_some_and(|p| p["text_elements"].as_array().is_none_or(Vec::is_empty))
            && parts.next().is_none();
        Queued {
            id: self.id.clone(),
            text: text
                .split("\nShared file: ")
                .next()
                .unwrap_or_default()
                .into(),
            editable,
        }
    }
}

impl Codex {
    pub async fn start_turn(self: &Arc<Self>, params: Value) -> Result<String> {
        Ok(self.request::<Started>("turn/start", params).await?.turn.id)
    }

    pub async fn queue(self: &Arc<Self>, id: &str) -> Result<Vec<Queued>> {
        let mut items = Vec::new();
        let mut params = json!({"threadId":id});
        loop {
            let page: Page<Submission> = self.request("thread/queue/list", params.clone()).await?;
            items.extend(page.data.iter().map(Submission::view));
            let Some(cursor) = page.next_cursor.filter(|s| !s.is_empty()) else {
                return Ok(items);
            };
            params["cursor"] = cursor.into();
        }
    }

    pub async fn change_queue(self: &Arc<Self>, id: &str, cmd: &Input) -> Result<Option<String>> {
        let mut query = json!({"threadId":id});
        loop {
            let page: Page<Submission> = self.request("thread/queue/list", query.clone()).await?;
            if let Some(item) = page
                .data
                .into_iter()
                .find(|i| Some(&i.id) == cmd.queued_id.as_ref())
            {
                let entry = item.view();
                ensure!(
                    Some(&entry.text) == cmd.expected_text.as_ref(),
                    "That queued message changed. Review it and try again."
                );
                let mut params = json!({"threadId":id,"queuedSubmissionId":item.id});
                if cmd.action == Action::EditQueued {
                    let text = &cmd.text;
                    ensure!(
                        entry.editable
                            && !text.trim().is_empty()
                            && text.encode_utf16().count() <= 32000,
                        "Cannot save this message."
                    );
                    let mut input = item.input;
                    for part in input.iter_mut().filter(|p| p["type"] == "text") {
                        let suffix = part["text"]
                            .as_str()
                            .and_then(|t| t.split_once("\nShared file: "))
                            .map_or(String::new(), |(_, p)| format!("\nShared file: {p}"));
                        part["text"] = json!(format!("{}{suffix}", text.trim()));
                    }
                    params["input"] = Value::Array(input);
                    self.execute("thread/queue/update", params).await?;
                    return Ok(None);
                }
                ensure!(
                    self.request::<Deleted>("thread/queue/delete", params)
                        .await?
                        .deleted,
                    "That message is no longer queued."
                );
                if cmd.action == Action::RemoveQueued {
                    return Ok(None);
                }
                let mut submission = json!({"threadId":id});
                submission["input"] = Value::Array(item.input);
                if let Some(client_id) = item.client_user_message_id {
                    submission["clientUserMessageId"] = client_id.into();
                }
                if let Some(metadata) = item.responsesapi_client_metadata {
                    submission["responsesapiClientMetadata"] = metadata;
                }
                let mut steer = submission.clone();
                steer["expectedTurnId"] = json!(cmd.turn);
                if let Err(e) = self.execute("turn/steer", steer).await {
                    ensure!(
                        e.is::<Rejected>(),
                        "Could not confirm steering. Check the conversation before retrying."
                    );
                    ensure!(
                        self.execute("thread/queue/add", submission).await.is_ok(),
                        "Could not steer or restore the queued message. Check the conversation."
                    );
                    bail!("Could not steer. The message was returned to the queue.")
                }
                return Ok(Some(entry.text));
            }
            let Some(cursor) = page.next_cursor.filter(|s| !s.is_empty()) else {
                bail!("That message is no longer queued.")
            };
            query["cursor"] = cursor.into();
        }
    }
}
