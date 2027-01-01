use crate::Engine as Agent;
use anyhow::{Result, bail, ensure};
use base64::{
    Engine,
    engine::general_purpose::{STANDARD, STANDARD_NO_PAD},
};
use serde::Deserialize;
use std::path::Path;
use tempfile::TempPath;
use tokio::{fs, io::AsyncWriteExt};

#[derive(Deserialize)]
pub struct Shared {
    pub name: String,
    #[serde(rename = "type")]
    pub mime: String,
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

pub struct Attachments {
    pub prompt: String,
    pub names: Vec<String>,
    pub images: Vec<String>,
    pub uploads: Vec<TempPath>,
}

pub async fn attach(engine: &Agent, text: &str, shared: Vec<Shared>) -> Result<Attachments> {
    let mut names = Vec::new();
    let mut image_names = Vec::new();
    let mut images = Vec::new();
    let mut uploads = Vec::new();
    let mut total = 0;
    for file in shared {
        let name = file.name;
        ensure!(
            !name.trim().is_empty()
                && !name.contains(['\n', '\r'])
                && name.encode_utf16().count() <= 32000,
            "Invalid attachment name."
        );
        let mime = file.mime.as_str();
        let bytes = if file.data.len().is_multiple_of(4) {
            STANDARD.decode(file.data)?
        } else {
            STANDARD_NO_PAD.decode(file.data)?
        };
        total += bytes.len();
        ensure!(
            total <= MEDIA_MB * 1024 * 1024,
            "Share up to {MEDIA_MB} MB per message."
        );
        let limit = if mime.starts_with("audio/") || mime.starts_with("video/") {
            MEDIA_MB
        } else {
            6
        };
        ensure!(
            !bytes.is_empty() && bytes.len() <= limit * 1024 * 1024,
            "Share a file up to {limit} MB."
        );
        if matches!(mime, "image/png" | "image/webp" | "image/jpeg") {
            images.push(format!("data:{mime};base64,{}", STANDARD.encode(bytes)));
            image_names.push(name);
        } else {
            uploads.push(upload(engine, mime, &bytes).await?);
            names.push(name);
        }
    }
    names.extend(image_names);
    let mut prompt = text.to_owned();
    if !names.is_empty() {
        prompt.push_str("\n\n");
        prompt.push_str(&names.join("\n"));
        for path in &uploads {
            prompt.push_str(&format!("\nShared file: {}", path.display()));
        }
    }
    Ok(Attachments {
        prompt,
        names,
        uploads,
        images,
    })
}

async fn upload(engine: &Agent, mime: &str, bytes: &[u8]) -> Result<TempPath> {
    let ext = match mime {
        "application/pdf" => "pdf",
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document" => "docx",
        t if t.starts_with("text/") => "txt",
        _ => {
            if let Some((_, ext)) = TYPES.iter().find(|(t, _)| *t == mime) {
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
    let (file, path) = tempfile::Builder::new()
        .prefix("upload-")
        .suffix(&format!(".{ext}"))
        .tempfile_in(folder.path())?
        .into_parts();
    let mut file = fs::File::from_std(file);
    file.write_all(bytes).await?;
    file.flush().await?;
    Ok(path)
}
