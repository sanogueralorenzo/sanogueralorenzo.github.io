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
    pub async fn chatgpt_token(&self, refresh: bool) -> Result<String> {
        #[derive(Deserialize)]
        #[serde(rename_all = "camelCase")]
        struct Auth {
            auth_method: Option<String>,
            auth_token: Option<String>,
        }

        let auth: Auth = self
            .codex
            .get("codex")
            .context("Configure the default Codex account to use dictation.")?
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
