use crate::Engine;
use anyhow::{Result, bail, ensure};
use bytes::Bytes;
use reqwest::{
    Client,
    multipart::{Form, Part},
    redirect::Policy,
};
use serde::{Deserialize, Serialize};
use serde_json::json;
use std::time::Duration;

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct Auth {
    auth_method: Option<String>,
    auth_token: Option<String>,
}

#[derive(Deserialize, Serialize)]
pub struct Transcript {
    #[serde(default)]
    pub text: String,
}

impl Engine {
    pub async fn transcribe(&self, mime: &str, bytes: Bytes) -> Result<Transcript> {
        let api = &self.codex["codex"];
        let ext = match mime {
            "audio/mp4" => "m4a",
            "audio/webm" => "webm",
            "audio/wav" => "wav",
            "audio/ogg" => "ogg",
            _ => bail!("No supported recording received."),
        };
        ensure!(!bytes.is_empty(), "No supported recording received.");
        let client = Client::builder()
            .redirect(Policy::none())
            .timeout(Duration::from_secs(45))
            .build()?;
        for refresh in [false, true] {
            let auth: Auth = api
                .request(
                    "getAuthStatus",
                    json!({"includeToken":true,"refreshToken":refresh}),
                )
                .await?;
            let token = auth.auth_token.as_deref().unwrap_or_default();
            ensure!(
                auth.auth_method.as_deref() == Some("chatgpt") && !token.is_empty(),
                "Sign into Codex with ChatGPT on the host."
            );
            let part = Part::stream_with_length(bytes.clone(), bytes.len() as u64)
                .file_name(format!("audio.{ext}"))
                .mime_str(mime)?;
            let res = client
                .post("https://chatgpt.com/backend-api/transcribe")
                .bearer_auth(token)
                .multipart(Form::new().part("file", part))
                .send()
                .await?;
            if res.status() == 401 {
                continue;
            }
            ensure!(
                res.status().is_success(),
                "Dictation failed ({}).",
                res.status().as_u16()
            );
            let result = res.json::<Transcript>().await?;
            let text = result.text.trim();
            ensure!(!text.is_empty(), "No speech detected. Try recording again.");
            return Ok(Transcript { text: text.into() });
        }
        bail!("Sign into Codex again on the host.")
    }
}
