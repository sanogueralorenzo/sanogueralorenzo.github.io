use super::{Codex, rpc::Rejected};
use anyhow::{Result, bail, ensure};
use serde_json::{Value, json};
use std::sync::Arc;

pub fn message(parts: &Value) -> String {
    let text = parts
        .as_array()
        .into_iter()
        .flatten()
        .filter_map(|p| p["text"].as_str())
        .filter(|s| !s.is_empty())
        .collect::<Vec<_>>()
        .join(" ");
    if text.is_empty() {
        "[Attachment]".into()
    } else {
        text
    }
}

pub fn input(prompt: &str, image: Option<String>) -> Vec<Value> {
    let mut input = vec![json!({"type":"text","text":prompt,"text_elements":[]})];
    if let Some(url) = image {
        input.push(json!({"type":"image","url":url}));
    }
    input
}

fn queued(item: &Value) -> Value {
    let text = message(&item["input"]);
    let mut parts = item["input"]
        .as_array()
        .into_iter()
        .flatten()
        .filter(|p| p["type"] == "text");
    let editable = parts
        .next()
        .is_some_and(|p| p["text_elements"].as_array().is_none_or(Vec::is_empty))
        && parts.next().is_none();
    json!({"id":item["id"],"text":text.split("\nShared file: ").next(),"editable":editable})
}

impl Codex {
    pub async fn queue(self: &Arc<Self>, id: &str) -> Result<Vec<Value>> {
        let mut items = Vec::new();
        let mut params = json!({"threadId":id});
        loop {
            let page = self.request("thread/queue/list", params.clone()).await?;
            items.extend(page["data"].as_array().into_iter().flatten().map(queued));
            if page["nextCursor"].as_str().is_none_or(str::is_empty) {
                return Ok(items);
            }
            params["cursor"] = page["nextCursor"].clone();
        }
    }

    pub async fn change_queue(self: &Arc<Self>, id: &str, cmd: &Value) -> Result<Option<String>> {
        let mut query = json!({"threadId":id});
        loop {
            let page = self.request("thread/queue/list", query.clone()).await?;
            if let Some(item) = page["data"]
                .as_array()
                .into_iter()
                .flatten()
                .find(|i| i["id"] == cmd["queuedId"])
            {
                let entry = queued(item);
                ensure!(
                    entry["text"] == cmd["expectedText"],
                    "That queued message changed. Review it and try again."
                );
                let mut params = json!({"threadId":id,"queuedSubmissionId":item["id"]});
                if cmd["action"] == "editQueued" {
                    let text = cmd["text"].as_str().unwrap_or_default();
                    ensure!(
                        entry["editable"] == true
                            && !text.trim().is_empty()
                            && text.encode_utf16().count() <= 32000,
                        "Cannot save this message."
                    );
                    let mut input = item["input"].clone();
                    for part in input
                        .as_array_mut()
                        .unwrap()
                        .iter_mut()
                        .filter(|p| p["type"] == "text")
                    {
                        let suffix = part["text"]
                            .as_str()
                            .and_then(|t| t.split_once("\nShared file: "))
                            .map_or(String::new(), |(_, p)| format!("\nShared file: {p}"));
                        part["text"] = json!(format!("{}{suffix}", text.trim()));
                    }
                    params["input"] = input;
                    self.request("thread/queue/update", params).await?;
                    return Ok(None);
                }
                ensure!(
                    self.request("thread/queue/delete", params).await?["deleted"] == true,
                    "That message is no longer queued."
                );
                if cmd["action"] == "removeQueued" {
                    return Ok(None);
                }
                let mut submission = json!({"threadId":id,"input":item["input"]});
                for field in ["clientUserMessageId", "responsesapiClientMetadata"] {
                    if let Some(value) = item.get(field) {
                        submission[field] = value.clone();
                    }
                }
                let mut steer = submission.clone();
                steer["expectedTurnId"] = cmd["turn"].clone();
                if let Err(e) = self.request("turn/steer", steer).await {
                    ensure!(
                        e.is::<Rejected>(),
                        "Could not confirm steering. Check the conversation before retrying."
                    );
                    ensure!(
                        self.request("thread/queue/add", submission).await.is_ok(),
                        "Could not steer or restore the queued message. Check the conversation."
                    );
                    bail!("Could not steer. The message was returned to the queue.")
                }
                return Ok(entry["text"].as_str().map(str::to_owned));
            }
            if page["nextCursor"].as_str().is_none_or(str::is_empty) {
                bail!("That message is no longer queued.")
            }
            query["cursor"] = page["nextCursor"].clone();
        }
    }
}
