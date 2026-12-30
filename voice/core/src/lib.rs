mod shorten;
use anyhow::{Result, bail, ensure};
use bytes::Bytes;
use reqwest::{
    Client,
    multipart::{Form, Part},
    redirect::Policy,
};
use serde::{Deserialize, Serialize};
pub use shorten::rewrite as shorten;
use std::time::Duration;

#[derive(Deserialize, Serialize)]
pub struct Transcript {
    #[serde(default)]
    pub text: String,
}

pub async fn transcribe<F: Future<Output = Result<String>>>(
    mime: &str,
    bytes: Bytes,
    should_shorten: bool,
    authorize: impl Fn(bool) -> F,
) -> Result<Transcript> {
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
        let token = authorize(refresh).await?;
        let part = Part::stream_with_length(bytes.clone(), bytes.len() as u64)
            .file_name(format!("audio.{ext}"))
            .mime_str(mime)?;
        let res = client
            .post("https://chatgpt.com/backend-api/transcribe")
            .bearer_auth(&token)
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
        let text = if should_shorten {
            shorten(&client, &token, text)
                .await
                .unwrap_or_else(|_| text.into())
        } else {
            text.into()
        };
        return Ok(Transcript { text });
    }
    bail!("Sign into Codex again on the host.")
}
