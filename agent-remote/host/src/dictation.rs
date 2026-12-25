use crate::codex::Codex;
use anyhow::{Result, bail, ensure};
use axum::body::Bytes;
use reqwest::{
    Client,
    multipart::{Form, Part},
    redirect::Policy,
};
use serde_json::{Value, json};
use std::{sync::Arc, time::Duration};

pub async fn transcribe(api: &Arc<Codex>, mime: &str, bytes: Bytes) -> Result<Value> {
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
        let auth = api
            .request(
                "getAuthStatus",
                json!({"includeToken":true,"refreshToken":refresh}),
            )
            .await?;
        let token = auth["authToken"].as_str().unwrap_or_default();
        ensure!(
            auth["authMethod"] == "chatgpt" && !token.is_empty(),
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
        let result = res.json::<Value>().await?;
        let text = result["text"].as_str().unwrap_or_default().trim();
        ensure!(!text.is_empty(), "No speech detected. Try recording again.");
        return Ok(json!({"text":text}));
    }
    bail!("Sign into Codex again on the host.")
}
