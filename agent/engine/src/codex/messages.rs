use super::{Codex, rpc::Page};

use anyhow::Result;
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
pub struct Submission {
    id: String,
    input: Vec<InputPart>,
    pub(crate) client_user_message_id: Option<String>,
    responsesapi_client_metadata: Option<Value>,
}

#[derive(Deserialize)]
struct InputPart {
    #[serde(rename = "type")]
    kind: String,
    text: Option<String>,
    text_elements: Option<Vec<Value>>,
    #[serde(flatten)]
    extra: serde_json::Map<String, Value>,
}
impl From<InputPart> for Value {
    fn from(part: InputPart) -> Value {
        let mut fields = part.extra;
        fields.insert("type".into(), part.kind.into());
        if let Some(text) = part.text {
            fields.insert("text".into(), text.into());
        }
        if let Some(elements) = part.text_elements {
            fields.insert("text_elements".into(), Value::Array(elements));
        }
        Value::Object(fields)
    }
}

#[derive(Clone, PartialEq, Serialize)]
pub struct Queued {
    pub id: String,
    pub request: Option<String>,
    pub text: String,
    pub editable: bool,
}

pub fn message<'a>(parts: impl Iterator<Item = &'a str>) -> String {
    let text = parts
        .filter(|s| !s.is_empty())
        .collect::<Vec<_>>()
        .join(" ");
    if text.is_empty() {
        "[Attachment]".into()
    } else {
        super::transcript::prompt(text)
    }
}

pub fn submission(id: &str, client_id: String, prompt: &str, images: Vec<String>) -> Value {
    let mut input = vec![json!({"type":"text","text":prompt,"text_elements":[]})];
    for url in images {
        let mut image = json!({"type":"image"});
        image["url"] = url.into();
        input.push(image);
    }
    let mut params = json!({"threadId":id,"clientUserMessageId":client_id});
    params["input"] = Value::Array(input);
    params
}

impl Submission {
    pub fn view(&self) -> Queued {
        let text = message(self.input.iter().filter_map(|p| p.text.as_deref()));
        let mut parts = self.input.iter().filter(|p| p.kind == "text");
        let editable = parts
            .next()
            .is_some_and(|p| p.text_elements.as_ref().is_none_or(Vec::is_empty))
            && parts.next().is_none();
        Queued {
            id: self.id.clone(),
            request: self
                .client_user_message_id
                .as_deref()
                .and_then(|id| id.strip_prefix("agent-queue-"))
                .map(str::to_owned),
            text: text
                .split("\nShared file: ")
                .next()
                .unwrap_or_default()
                .into(),
            editable,
        }
    }

    pub fn params(self, id: &str) -> Value {
        let mut submission = json!({"threadId":id});
        submission["input"] = self.input.into_iter().collect();
        if let Some(client_id) = self.client_user_message_id {
            submission["clientUserMessageId"] = client_id.into();
        }
        if let Some(metadata) = self.responsesapi_client_metadata {
            submission["responsesapiClientMetadata"] = metadata;
        }
        submission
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

    pub async fn queued(
        self: &Arc<Self>,
        id: &str,
        queued_id: &str,
        client_id: Option<&str>,
    ) -> Result<Option<Submission>> {
        let mut query = json!({"threadId":id});
        loop {
            let page: Page<Submission> = self.request("thread/queue/list", query.clone()).await?;
            if let Some(item) = page.data.into_iter().find(|i| {
                i.id == queued_id
                    || client_id.is_some() && i.client_user_message_id.as_deref() == client_id
            }) {
                return Ok(Some(item));
            }
            let Some(cursor) = page.next_cursor.filter(|s| !s.is_empty()) else {
                return Ok(None);
            };
            query["cursor"] = cursor.into();
        }
    }

    pub async fn delete(self: &Arc<Self>, id: &str, queued_id: &str) -> Result<bool> {
        let params = json!({"threadId":id,"queuedSubmissionId":queued_id});
        Ok(self
            .request::<Deleted>("thread/queue/delete", params)
            .await?
            .deleted)
    }

    pub async fn edit(self: &Arc<Self>, id: &str, item: Submission, text: &str) -> Result<()> {
        let mut params = json!({"threadId":id,"queuedSubmissionId":item.id});
        let mut input = item.input;
        for part in input.iter_mut().filter(|p| p.kind == "text") {
            let suffix = part
                .text
                .as_deref()
                .and_then(|t| t.split_once("\nShared file: "))
                .map_or(String::new(), |(_, p)| format!("\nShared file: {p}"));
            part.text = Some(format!("{}{suffix}", text.trim()));
        }
        params["input"] = input.into_iter().collect();
        self.execute("thread/queue/update", params).await
    }
}
