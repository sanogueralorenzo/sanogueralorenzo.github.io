use super::Panel;
use anyhow::{Result, bail, ensure};
use axum::{
    body::Body,
    response::{IntoResponse, Response},
};
use regex::Regex;
use serde_json::{Value, json};
use std::{collections::VecDeque, convert::Infallible, sync::LazyLock, time::Duration};
use tokio::{
    sync::{mpsc, oneshot},
    time::Instant,
};
use uuid::Uuid;

pub type Command = (Value, oneshot::Sender<Result<()>>);
pub struct Request {
    pub state: Value,
    pub send: mpsc::Sender<Command>,
}

struct Model {
    id: String,
    panel: Panel,
    sequence: usize,
    events: String,
    message: Value,
    text: String,
    words: VecDeque<String>,
    pace: Duration,
    complete: bool,
    next: Option<Instant>,
    status: &'static str,
}

impl Drop for Model {
    fn drop(&mut self) {
        self.panel.inner.lock().requests.shift_remove(&self.id);
        self.panel.update("Model request closed");
    }
}

pub fn response(panel: Panel, input: &Value) -> Response {
    let id = Uuid::new_v4().to_string();
    let last = input
        .as_array()
        .into_iter()
        .flatten()
        .rev()
        .find(|v| v["role"] == "user" || v["type"] == "function_call_output");
    let prompt = match last {
        Some(p) if p["type"] == "function_call_output" => {
            format!("Tool result · {}", p["output"].as_str().unwrap_or_default())
        }
        Some(p) => crate::codex::messages::message(
            p["content"]
                .as_array()
                .into_iter()
                .flatten()
                .filter_map(|part| part["text"].as_str()),
        ),
        None => "Attachment".into(),
    };
    let (send, mut rx) = mpsc::channel::<Command>(8);
    let state = json!({"id":id,"prompt":prompt.chars().take(240).collect::<String>(),"status":"Waiting","text":""});
    panel
        .inner
        .lock()
        .requests
        .insert(id.clone(), Request { state, send });
    panel.update("Model request received");
    let message =
        json!({"type":"message","id":format!("msg_{id}"),"role":"assistant","content":[]});
    let mut model = Model {
        id,
        panel,
        sequence: 0,
        events: String::new(),
        message,
        text: String::new(),
        words: VecDeque::new(),
        pace: Duration::ZERO,
        complete: false,
        next: None,
        status: "Waiting",
    };
    model.emit(
        "response.created",
        json!({"response":{"id":model.id,"status":"in_progress","output":[]}}),
    );
    let stream = async_stream::stream! {
        loop {
            if !model.events.is_empty() {
                yield Ok::<_, Infallible>(std::mem::take(&mut model.events));
            }
            if model.status == "Closed" { break }
            tokio::select! {
                cmd = rx.recv() => {
                    let Some((cmd, reply)) = cmd else { break };
                    let _ = reply.send(model.control(&cmd));
                }
                _ = tick_at(model.next) => model.tick(),
            }
            if let Some(r) = model.panel.inner.lock().requests.get_mut(&model.id) {
                r.state["text"] = json!(model.text);
                r.state["status"] = json!(model.status);
            }
            model.panel.update("");
        }
    };
    (
        [("content-type", "text/event-stream")],
        Body::from_stream(stream),
    )
        .into_response()
}

async fn tick_at(next: Option<Instant>) {
    match next {
        Some(deadline) => tokio::time::sleep_until(deadline).await,
        None => std::future::pending().await,
    }
}

impl Model {
    fn emit(&mut self, kind: &str, mut fields: Value) {
        fields["type"] = json!(kind);
        fields["sequence_number"] = json!(self.sequence);
        self.sequence += 1;
        self.events
            .push_str(&format!("event: {kind}\ndata: {fields}\n\n"));
    }

    fn append(&mut self, delta: String) {
        if self.text.is_empty() {
            self.emit(
                "response.output_item.added",
                json!({"output_index":0,"item":self.message}),
            );
            self.emit("response.content_part.added",json!({"output_index":0,"content_index":0,"item_id":self.message["id"],"part":{"type":"output_text","text":"","annotations":[]}}));
        }
        self.text.push_str(&delta);
        self.emit(
            "response.output_text.delta",
            json!({"output_index":0,"content_index":0,"item_id":self.message["id"],"delta":delta}),
        );
    }

    fn finish(&mut self, action: &str, tool: Option<(&str, Value)>) {
        if action == "finish" && !self.words.is_empty() {
            let delta = self.words.drain(..).collect();
            self.append(delta);
        }
        let mut output = vec![];
        if !self.text.is_empty() {
            let part = json!({"type":"output_text","text":self.text,"annotations":[]});
            self.message["content"] = json!([part]);
            self.emit("response.output_text.done",json!({"output_index":0,"content_index":0,"item_id":self.message["id"],"text":self.text}));
            self.emit("response.content_part.done",json!({"output_index":0,"content_index":0,"item_id":self.message["id"],"part":part}));
            self.emit(
                "response.output_item.done",
                json!({"output_index":0,"item":self.message}),
            );
            output.push(self.message.take());
        }
        if let Some((name, args)) = tool {
            let mut item = json!({"type":"function_call","id":format!("fc_{}",self.id),"call_id":format!("call_{}",self.id),"name":name,"arguments":args.to_string()});
            if name != "exec_command" {
                item["namespace"] = json!("goals");
            }
            for event in ["response.output_item.added", "response.output_item.done"] {
                self.emit(event, json!({"output_index":output.len(),"item":item}));
            }
            output.push(item);
        }
        let status = if action == "fail" {
            "failed"
        } else {
            "completed"
        };
        let mut response = json!({"id":self.id,"status":status,"output":output});
        if action == "fail" {
            response["error"] = json!({"code":"invalid_prompt","message":"Mock model failure"});
        }
        self.emit(&format!("response.{status}"), json!({"response":response}));
        self.status = "Closed";
    }

    fn tick(&mut self) {
        if let Some(word) = self.words.pop_front() {
            self.append(word);
        }
        self.next = None;
        if self.words.is_empty() {
            self.status = "Waiting";
            if self.complete {
                self.finish("finish", None);
            }
        } else {
            self.status = "Streaming";
            self.next = Some(Instant::now() + self.pace);
        }
    }

    fn control(&mut self, c: &Value) -> Result<()> {
        let action = c["action"].as_str().unwrap_or_default();
        match action {
            "approve" => self.finish(action, Some(("exec_command", json!({"cmd":"uname -s"})))),
            "createGoal" => {
                let objective = c["objective"].as_str().unwrap_or_default().trim();
                ensure!(
                    !objective.is_empty() && objective.encode_utf16().count() <= 4000,
                    "Enter an objective up to 4,000 characters."
                );
                self.finish(
                    action,
                    Some(("create_goal", json!({"objective":objective}))),
                );
            }
            "completeGoal" => {
                self.finish(action, Some(("update_goal", json!({"status":"complete"}))))
            }
            "finish" | "fail" => self.finish(action, None),
            "pause" if self.next.is_some() => {
                self.next = None;
                self.status = "Paused";
            }
            "resume" if self.status == "Paused" => self.tick(),
            "stream" if self.status == "Waiting" => {
                let text = c["text"].as_str().unwrap_or_default().trim();
                let pace = c["pace"].as_u64().unwrap_or(0);
                let delay = c["delay"].as_u64().unwrap_or(u64::MAX);
                ensure!(
                    !text.is_empty() && (20..=10000).contains(&pace) && delay <= 300000,
                    "Check the text and timing values."
                );
                static WORD: LazyLock<Regex> = LazyLock::new(|| Regex::new(r"\s*\S+").unwrap());
                self.words = WORD
                    .find_iter(text)
                    .map(|m| m.as_str().to_owned())
                    .collect();
                if !self.text.is_empty()
                    && let Some(first) = self.words.front_mut()
                {
                    first.insert(0, ' ');
                }
                self.next = Some(Instant::now() + Duration::from_millis(delay));
                self.pace = Duration::from_millis(pace);
                self.status = if delay == 0 { "Streaming" } else { "Delayed" };
                self.complete = c["complete"] == true;
            }
            _ => bail!("That action is no longer available."),
        }
        Ok(())
    }
}
