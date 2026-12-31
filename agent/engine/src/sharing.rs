use crate::Engine as Agent;
use anyhow::{Result, bail, ensure};
use base64::{
    Engine,
    engine::general_purpose::{STANDARD, STANDARD_NO_PAD},
};
use serde::Deserialize;
use std::{path::Path, time::Duration};
use tokio::{fs, io::AsyncWriteExt};
use uuid::Uuid;

#[derive(Deserialize)]
pub struct Shared {
    pub name: String,
    #[serde(default, rename = "type")]
    pub mime: String,
    #[serde(default)]
    pub data: String,
}

pub const MEDIA_MB: usize = 24;
const TYPES: &[(&str, &str)] = &[
    ("image/gif", "gif"),
    ("image/apng", "apng"),
    ("image/avif", "avif"),
    ("image/bmp", "bmp"),
    ("image/svg+xml", "svg"),
    ("audio/mpeg", "mp3"),
    ("audio/mp4", "m4a"),
    ("audio/x-m4a", "m4a"),
    ("audio/wav", "wav"),
    ("audio/x-wav", "wav"),
    ("audio/ogg", "ogg"),
    ("audio/aac", "aac"),
    ("audio/flac", "flac"),
    ("audio/opus", "opus"),
    ("audio/webm", "weba"),
    ("video/mp4", "mp4"),
    ("video/quicktime", "mov"),
    ("video/webm", "webm"),
    ("video/ogg", "ogv"),
    ("video/3gpp", "3gp"),
    ("video/x-matroska", "mkv"),
];

impl Agent {
    pub fn upload_folder(&self) -> Option<&Path> {
        self.uploads.get().map(tempfile::TempDir::path)
    }
}

pub async fn attach(
    engine: &Agent,
    text: &str,
    shared: Option<Shared>,
) -> Result<(String, Option<String>)> {
    let Some(shared) = shared else {
        return Ok((text.into(), None));
    };
    let name = shared.name;
    ensure!(
        !name.trim().is_empty() && name.encode_utf16().count() <= 32000,
        "Share up to 32,000 characters."
    );
    let mime = shared.mime.as_str();
    let data = shared.data.as_str();
    let prompt = format!("{text}\n\n{name}");
    if mime.is_empty() && data.is_empty() {
        return Ok((prompt, None));
    }
    let media = TYPES.iter().find(|(t, _)| *t == mime);
    let limit = if mime.starts_with("audio/") || mime.starts_with("video/") {
        MEDIA_MB
    } else {
        6
    };
    let bytes = if data.len().is_multiple_of(4) {
        STANDARD.decode(data)?
    } else {
        STANDARD_NO_PAD.decode(data)?
    };
    ensure!(
        !bytes.is_empty() && bytes.len() <= limit * 1024 * 1024,
        "Share a file up to {limit} MB."
    );
    let ext = match mime {
        "image/png" | "image/webp" | "image/jpeg" => {
            return Ok((
                prompt,
                Some(format!("data:{mime};base64,{}", STANDARD.encode(bytes))),
            ));
        }
        "application/pdf" => "pdf",
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document" => "docx",
        t if t.starts_with("text/") => "txt",
        _ => {
            if let Some((_, ext)) = media {
                ext
            } else {
                bail!("Share a supported image, audio, video, PDF, DOCX or text file.")
            }
        }
    };
    let folder = engine
        .uploads
        .get_or_try_init(|| async { tempfile::Builder::new().prefix("agent-files-").tempdir() })
        .await?;
    let path = folder.path().join(format!("{}.{ext}", Uuid::new_v4()));
    let mut file = fs::OpenOptions::new()
        .write(true)
        .create_new(true)
        .mode(0o600)
        .open(&path)
        .await?;
    file.write_all(&bytes).await?;
    file.flush().await?;
    let prompt = format!("{prompt}\nShared file: {}", path.display());
    tokio::spawn(async move {
        tokio::time::sleep(Duration::from_secs(3600)).await;
        let _ = fs::remove_file(path).await;
    });
    Ok((prompt, None))
}
