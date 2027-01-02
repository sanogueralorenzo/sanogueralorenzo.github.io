use crate::{Engine, Exchange, claude};
use anyhow::{Context, Result};
use serde_json::Value;
use std::path::Path;

pub struct Generation {
    pub source: &'static str,
    pub effort: Option<&'static str>,
    pub instructions: &'static str,
    pub rules: &'static str,
    pub prompt: String,
    pub schema: Value,
}

impl Engine {
    pub async fn generate_isolated(&self, row: &Exchange, task: Generation) -> Result<String> {
        let (provider, _) = row.key.split_once(':').context("Missing provider.")?;
        if let Some(api) = self.codex.get(provider) {
            return api
                .generate(Path::new(&row.cwd), Some("gpt-6-luna"), task)
                .await;
        }
        let config = self
            .config
            .providers
            .get(provider)
            .context("Missing provider.")?;
        claude::generate(&config.home, task).await
    }
}
