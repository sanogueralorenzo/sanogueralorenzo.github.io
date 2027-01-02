use super::{Codex, Event, Item};
use anyhow::{Context, Result, ensure};
use parking_lot::Mutex;
use serde::Deserialize;
use serde_json::{Value, json};
use std::{collections::HashMap, path::Path, sync::Arc, time::Duration};
use tokio::sync::oneshot;

pub(crate) struct Generation {
    pub source: &'static str,
    pub model: Option<&'static str>,
    pub effort: Option<&'static str>,
    pub instructions: &'static str,
    pub rules: &'static str,
    pub prompt: String,
    pub schema: Value,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct Started {
    thread: Temporary,
    model: String,
    isolated_dynamic_tools: Option<bool>,
}
#[derive(Deserialize)]
struct Temporary {
    id: String,
    ephemeral: Option<bool>,
}

struct Pending {
    output: String,
    done: oneshot::Sender<String>,
}

#[derive(Default)]
pub(super) struct Generations(Mutex<HashMap<String, Pending>>);

impl Generations {
    pub(super) fn notify(&self, method: &str, event: &Event) {
        match method {
            "item/completed" => {
                if let Some(Item::AgentMessage { text, phase }) = &event.item
                    && phase.as_deref() != Some("commentary")
                    && let Some(pending) = self.0.lock().get_mut(&event.thread_id)
                {
                    pending.output.clone_from(text);
                }
            }
            "turn/completed" => {
                if let Some(pending) = self.0.lock().remove(&event.thread_id)
                    && event.turn.as_ref().and_then(|t| t.status.as_deref()) == Some("completed")
                {
                    let _ = pending.done.send(pending.output);
                }
            }
            _ => {}
        }
    }
}

impl Codex {
    pub(crate) async fn generate(self: &Arc<Self>, cwd: &Path, task: Generation) -> Result<String> {
        let params = json!({
            "cwd":cwd,"ephemeral":true,"threadSource":task.source,"permissions":":read-only",
            "approvalPolicy":"never","runtimeWorkspaceRoots":[],"environments":[],
            "model":task.model,"isolatedDynamicTools":true,"dynamicTools":[],
            "baseInstructions":task.instructions,"developerInstructions":task.rules
        });
        let api = self.clone();
        let (mut reply, result) = oneshot::channel();
        tokio::spawn(async move {
            let started: Started = match api.request("thread/start", params).await {
                Ok(started) => started,
                Err(e) => {
                    let _ = reply.send(Err(e));
                    return;
                }
            };
            let id = &started.thread.id;
            let output = api.generate_text(&started, task, &mut reply).await;
            api.generations.0.lock().remove(id);
            let _ = reply.send(output);
            let _ = api
                .execute("thread/unsubscribe", json!({"threadId":id}))
                .await;
        });
        result.await?
    }

    async fn generate_text(
        self: &Arc<Self>,
        started: &Started,
        task: Generation,
        reply: &mut oneshot::Sender<Result<String>>,
    ) -> Result<String> {
        let id = &started.thread.id;
        ensure!(
            started.isolated_dynamic_tools == Some(true)
                && started.thread.ephemeral == Some(true)
                && task.model.is_none_or(|m| m == started.model),
            "Could not isolate generation with the requested model."
        );
        ensure!(!reply.is_closed(), "Generation canceled.");
        let (done, response) = oneshot::channel();
        self.generations.0.lock().insert(
            id.clone(),
            Pending {
                output: String::new(),
                done,
            },
        );
        let turn = self
            .start_turn(json!({
                "threadId":id,"effort":task.effort,"environments":[],
                "input":[{"type":"text","text":task.prompt,"text_elements":[]}],
                "permissions":":read-only","runtimeWorkspaceRoots":[],
                "outputSchema":task.schema
            }))
            .await?;
        tokio::select! {
            output = response => return output.context("Generation stopped."),
            _ = tokio::time::sleep(Duration::from_secs(30)) => {}
            _ = reply.closed() => {}
        }
        let _ = self
            .execute("turn/interrupt", json!({"threadId":id,"turnId":turn}))
            .await;
        anyhow::bail!("Generation canceled.")
    }
}
