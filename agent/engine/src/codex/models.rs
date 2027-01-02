use super::{Codex, rpc::Page};

use crate::{CommandError, Engine, turn::ModelSettings};
use anyhow::{Context, Result, ensure};
use serde::{Deserialize, Serialize};
use serde_json::json;
use std::sync::Arc;

#[derive(Deserialize, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Effort {
    pub reasoning_effort: String,
}

#[derive(Deserialize, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Model {
    pub model: String,
    pub display_name: String,
    pub default_reasoning_effort: String,
    pub supported_reasoning_efforts: Vec<Effort>,
}

pub enum Models {
    Available {
        models: Vec<Model>,
        model: Option<String>,
        effort: Option<String>,
    },
    Settings(ModelSettings),
}

impl Codex {
    pub(super) async fn models(self: &Arc<Self>, provider: &str) -> Result<Vec<Model>> {
        let mut models = Vec::new();
        let mut query = json!({"modelProvider":provider});
        loop {
            let page: Page<Model> = self.request("model/list", query.clone()).await?;
            models.extend(page.data);
            let Some(cursor) = page.next_cursor.filter(|c| !c.is_empty()) else {
                return Ok(models);
            };
            query["cursor"] = cursor.into();
        }
    }
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct Thread {
    model_provider: String,
    model: Option<String>,
    reasoning_effort: Option<String>,
    status: super::history::Kind,
}

impl Engine {
    pub async fn models(&self, key: &str, change: Option<ModelSettings>) -> Result<Models> {
        let (provider, id) = key.split_once(':').context("Missing thread.")?;
        let api = self
            .codex
            .get(provider)
            .context("Model selection requires Codex.")?;
        let _guard = change.as_ref().map(|_| self.lock(key.into())).transpose()?;
        let thread: Thread = api.thread(id).await?;
        let models = api.models(&thread.model_provider).await?;
        let Some(change) = change else {
            return Ok(Models::Available {
                models,
                model: thread.model,
                effort: thread.reasoning_effort,
            });
        };
        let current = thread.model.as_deref();
        let selected = change.model.as_deref().or(current);
        let model = models
            .iter()
            .find(|m| Some(m.model.as_str()) == selected)
            .context(CommandError::ModelUnavailable)?;
        let supports = |value: &str| {
            model
                .supported_reasoning_efforts
                .iter()
                .any(|e| e.reasoning_effort == value)
        };
        let mut params = json!({"threadId":id});
        if let Some(effort) = change.effort {
            ensure!(
                supports(&effort),
                "Reasoning effort unavailable for this model."
            );
            params["effort"] = effort.into();
        } else if !model.supported_reasoning_efforts.is_empty() {
            let effort = thread.reasoning_effort.as_deref().filter(|e| supports(e));
            params["effort"] = json!(effort.unwrap_or(&model.default_reasoning_effort));
        }
        if let Some(name) = change.model {
            params["model"] = name.into();
        }
        if thread.status.kind == "notLoaded" {
            api.resume(id).await?;
        }
        api.execute("thread/settings/update", params).await?;
        let settings = api.session(id).await?.settings;
        self.store.lock().set_model(key, &settings);
        Ok(Models::Settings(settings))
    }
}
