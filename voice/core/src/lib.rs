mod shorten;
use anyhow::{Result, bail, ensure};
use bytes::Bytes;
use reqwest::{
    Client,
    header::{HeaderMap, HeaderValue},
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

pub struct Account<'a> {
    pub token: &'a str,
    pub workspace: &'a str,
    pub originator: &'a str,
}

pub async fn transcribe_once(
    mime: &str,
    bytes: Bytes,
    should_shorten: bool,
    account: Account<'_>,
) -> Result<Transcript> {
    let ext = match mime {
        "audio/mp4" => "m4a",
        "audio/webm" => "webm",
        "audio/wav" => "wav",
        "audio/ogg" => "ogg",
        _ => bail!("No supported recording received."),
    };
    ensure!(!bytes.is_empty(), "No supported recording received.");
    let mut headers = HeaderMap::new();
    if !account.workspace.is_empty() {
        headers.insert(
            "chatgpt-account-id",
            HeaderValue::from_str(account.workspace)?,
        );
    }
    if !account.originator.is_empty() {
        headers.insert("originator", HeaderValue::from_str(account.originator)?);
    }
    let client = Client::builder()
        .default_headers(headers)
        .redirect(Policy::none())
        .timeout(Duration::from_secs(45))
        .build()?;
    let part = Part::stream_with_length(bytes.clone(), bytes.len() as u64)
        .file_name(format!("audio.{ext}"))
        .mime_str(mime)?;
    let res = client
        .post("https://chatgpt.com/backend-api/transcribe")
        .bearer_auth(account.token)
        .multipart(Form::new().part("file", part))
        .send()
        .await?
        .error_for_status()?;
    ensure!(
        res.status().is_success(),
        "Dictation failed ({}).",
        res.status().as_u16()
    );
    let result = res.json::<Transcript>().await?;
    let text = result.text.trim();
    ensure!(!text.is_empty(), "No speech detected. Try recording again.");
    let text = if should_shorten {
        shorten(&client, account.token, text)
            .await
            .unwrap_or_else(|_| text.into())
    } else {
        text.into()
    };
    Ok(Transcript { text })
}

pub fn status(error: &anyhow::Error) -> Option<u16> {
    error
        .downcast_ref::<reqwest::Error>()?
        .status()
        .map(|v| v.as_u16())
}

pub async fn transcribe<F: Future<Output = Result<String>>>(
    mime: &str,
    bytes: Bytes,
    should_shorten: bool,
    authorize: impl Fn(bool) -> F,
) -> Result<Transcript> {
    for refresh in [false, true] {
        let token = authorize(refresh).await?;
        let account = Account {
            token: &token,
            workspace: "",
            originator: "",
        };
        match transcribe_once(mime, bytes.clone(), should_shorten, account).await {
            Err(error) if status(&error) == Some(401) => continue,
            Err(error) if status(&error).is_some() => {
                bail!("Dictation failed ({}).", status(&error).unwrap())
            }
            other => return other,
        }
    }
    bail!("Sign into Codex again on the host.")
}
