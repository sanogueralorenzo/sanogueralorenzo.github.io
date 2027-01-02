use super::Codex;
use crate::{Engine, Generation};
use anyhow::{Result, ensure};
use serde::Deserialize;
use serde_json::json;
use std::{
    path::{Path, PathBuf},
    sync::Arc,
};

pub type FirstInput = fn(CodexThread, &str);

pub struct CodexThread {
    api: Arc<Codex>,
    id: String,
    cwd: PathBuf,
}

impl Engine {
    pub fn on_codex_first_input(&self, handler: FirstInput) -> Result<()> {
        for api in self.codex.values() {
            api.on_first_input(handler)?;
        }
        Ok(())
    }
}

impl Codex {
    pub(super) fn on_first_input(&self, handler: FirstInput) -> Result<()> {
        ensure!(
            self.first_input.set(handler).is_ok(),
            "First input handler already registered."
        );
        Ok(())
    }

    pub(crate) fn first_input(self: &Arc<Self>, id: &str, cwd: &Path, text: &str) {
        if let Some(handler) = self.first_input.get() {
            handler(
                CodexThread {
                    api: self.clone(),
                    id: id.into(),
                    cwd: cwd.into(),
                },
                text,
            );
        }
    }

    pub(crate) async fn set_name(self: &Arc<Self>, id: &str, name: &str) -> Result<()> {
        self.execute("thread/name/set", json!({"threadId":id,"name":name}))
            .await
    }
}

impl CodexThread {
    pub async fn supports_chatgpt_model(&self, model: &str) -> Result<bool> {
        #[derive(Deserialize)]
        struct Settings {
            config: Config,
        }
        #[derive(Deserialize)]
        struct Config {
            model_provider: Option<String>,
        }
        let settings: Settings = self
            .api
            .request("config/read", json!({"cwd":self.cwd}))
            .await?;
        Ok(settings
            .config
            .model_provider
            .as_deref()
            .unwrap_or("openai")
            == "openai"
            && self.api.chatgpt_account().await?
            && self
                .api
                .models("openai")
                .await?
                .iter()
                .any(|m| m.model == model))
    }

    pub async fn generate_isolated(
        &self,
        model: Option<&'static str>,
        task: Generation,
    ) -> Result<String> {
        self.api.generate(&self.cwd, model, task).await
    }

    pub async fn name(&self) -> Result<Option<String>> {
        #[derive(Deserialize)]
        struct Named {
            name: Option<String>,
        }
        Ok(self.api.thread::<Named>(&self.id).await?.name)
    }

    pub async fn set_name(&self, name: &str) -> Result<()> {
        self.api.set_name(&self.id, name).await
    }
}
