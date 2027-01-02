use super::Codex;
use crate::Engine;
use anyhow::{Context, Result, ensure};
use serde::Deserialize;
use serde_json::json;
use std::sync::Arc;

impl Codex {
    pub(super) async fn chatgpt_account(self: &Arc<Self>) -> Result<bool> {
        #[derive(Deserialize)]
        struct Account {
            account: Option<super::history::Kind>,
        }
        let result: Account = self
            .request("account/read", json!({"refreshToken":false}))
            .await?;
        Ok(result.account.is_some_and(|a| a.kind == "chatgpt"))
    }
}

impl Engine {
    pub async fn dictation_token(&self, caller: &str, refresh: bool) -> Result<String> {
        #[derive(Deserialize)]
        #[serde(rename_all = "camelCase")]
        struct Auth {
            auth_method: Option<String>,
            auth_token: Option<String>,
        }

        let auth: Auth = self
            .config
            .dictation_provider(caller)
            .and_then(|provider| self.codex.get(provider))
            .context("Set defaultVoice to a Codex command in config.json to use dictation.")?
            .request(
                "getAuthStatus",
                json!({"includeToken":true,"refreshToken":refresh}),
            )
            .await?;
        let token = auth.auth_token.unwrap_or_default();
        ensure!(
            auth.auth_method.as_deref() == Some("chatgpt") && !token.is_empty(),
            "Sign into Codex with ChatGPT on the host."
        );
        Ok(token)
    }
}
