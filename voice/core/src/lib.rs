#[cfg(feature = "native")]
mod native;
mod shorten;

use anyhow::{Result, bail, ensure};
use bytes::Bytes;
use reqwest::{
    Client, RequestBuilder,
    multipart::{Form, Part},
    redirect::Policy,
};
use serde::{Deserialize, Serialize};
use std::{sync::LazyLock, time::Duration};

static CLIENT: LazyLock<reqwest::Result<Client>> = LazyLock::new(|| {
    Client::builder()
        .redirect(Policy::none())
        .timeout(Duration::from_secs(45))
        .build()
});

#[derive(Deserialize, Serialize)]
pub struct Transcript {
    #[serde(default)]
    pub text: String,
}

struct Account<'a> {
    token: &'a str,
    workspace: &'a str,
    originator: &'a str,
}

impl Account<'_> {
    fn post(&self, url: &str) -> Result<RequestBuilder> {
        let client = CLIENT
            .as_ref()
            .map_err(|e| anyhow::anyhow!(e.to_string()))?;
        let mut request = client.post(url).bearer_auth(self.token);
        if !self.workspace.is_empty() {
            request = request.header("chatgpt-account-id", self.workspace);
        }
        if !self.originator.is_empty() {
            request = request.header("originator", self.originator);
        }
        Ok(request)
    }
}

async fn transcribe_once(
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
    let length = bytes.len() as u64;
    let part = Part::stream_with_length(bytes, length)
        .file_name(format!("audio.{ext}"))
        .mime_str(mime)?;
    let res = account
        .post("https://chatgpt.com/backend-api/transcribe")?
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
        shorten::rewrite(&account, text)
            .await
            .unwrap_or_else(|_| text.into())
    } else {
        text.into()
    };
    Ok(Transcript { text })
}

fn status(error: &anyhow::Error) -> Option<u16> {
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
