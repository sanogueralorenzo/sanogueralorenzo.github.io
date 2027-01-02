use super::Host;
use super::Reply;
use super::{Action, Input};
use crate::access::Device;
use agent_engine::Exchange;
use anyhow::{Context, Result, ensure};
use axum::{
    extract::Request,
    http::{HeaderMap, HeaderValue, header},
    response::{IntoResponse, Response},
};
use indexmap::IndexMap;
use parking_lot::Mutex;
use percent_encoding::percent_decode_str;
use std::{
    os::unix::fs::PermissionsExt,
    path::{Component, Path, PathBuf},
    time::{Duration, Instant},
};
use tokio::{fs, process::Command};
use tower_http::services::ServeFile;
use uuid::Uuid;

#[derive(Debug)]
pub(super) struct Missing(&'static str);
impl std::fmt::Display for Missing {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        f.write_str(self.0)
    }
}
impl std::error::Error for Missing {}

const LIFE: Duration = Duration::from_secs(3600);

struct Grant {
    path: PathBuf,
    device: Device,
    created: Instant,
}

#[derive(Default)]
pub(super) struct Files(Mutex<IndexMap<Uuid, Grant>>);

pub(super) fn local(headers: &HeaderMap) -> bool {
    let Some(host) = headers.get(header::HOST).and_then(|v| v.to_str().ok()) else {
        return false;
    };
    matches!(host.split(':').next(), Some("localhost" | "127.0.0.1"))
        && headers
            .get(header::ORIGIN)
            .is_some_and(|v| v == format!("http://{host}").as_str())
        && !headers.contains_key("x-forwarded-for")
}

fn linked(answer: &str, target: &str) -> bool {
    !target.is_empty()
        && target.len() <= 4096
        && (answer.contains(&format!("]({target})"))
            || answer.contains(&format!("](<{target}>)"))
            || answer.contains(&format!("`{target}`"))
            || answer.lines().any(|line| {
                let line = line.trim();
                line == target || visualization(line).as_deref() == Some(target)
            }))
}

fn visualization(line: &str) -> Option<String> {
    #[derive(serde::Deserialize)]
    struct Visualization {
        path: String,
    }
    let data = line
        .strip_prefix("\u{e200}visualize\u{e202}")?
        .strip_suffix('\u{e201}')?;
    let path = serde_json::from_str::<Visualization>(data).ok()?.path;
    html(Path::new(&path)).then_some(path)
}

async fn resolve(host: &Host, row: &Exchange, target: &str, index: usize) -> Result<PathBuf> {
    let home = &host.engine.config.home;
    let (root, relative) = if target.is_empty() {
        let shared = host
            .engine
            .upload_folder()
            .context(Missing("Attachment expired."))?;
        let path = row
            .uploads
            .get(index)
            .context(Missing("Attachment unavailable."))?;
        ensure!(
            path.parent() == Some(shared),
            Missing("Attachment unavailable.")
        );
        (
            shared.to_owned(),
            PathBuf::from(path.file_name().context("Attachment unavailable.")?),
        )
    } else {
        let decoded = percent_decode_str(target).decode_utf8()?;
        ensure!(
            linked(&row.body().answer, target)
                || linked(&row.body().answer, &decoded)
                || (decoded.starts_with('/')
                    && linked(&row.body().answer, &format!("file://{decoded}"))),
            Missing("File unavailable.")
        );
        let path = decoded.strip_prefix("file://").unwrap_or(&decoded);
        let cwd = Path::new(&row.cwd);
        let path = if let Some(name) = path.strip_prefix("~/") {
            home.join(name)
        } else {
            cwd.join(path)
        };
        let mut roots = vec![home.join("Downloads"), home.join("Desktop")];
        if cwd.is_absolute() && cwd != home && cwd.parent().is_some() {
            roots.push(cwd.to_owned());
        }
        if let Some((name, thread)) = row.key.split_once(':')
            && let Some(provider) = host.engine.config.providers.get(name)
            && provider.codex
        {
            roots.push(provider.home.join("generated_images"));
            let visualizations = provider.home.join("visualizations");
            if let Ok(relative) = path.strip_prefix(&visualizations)
                && relative.iter().nth(3) == Some(thread.as_ref())
            {
                roots.push(visualizations);
            }
        }
        roots
            .into_iter()
            .find_map(|root| {
                let file = path.strip_prefix(&root).ok()?.to_owned();
                Some((root, file))
            })
            .context(Missing("File outside shared folders."))?
    };
    ensure!(
        relative
            .components()
            .all(|c| matches!(c,Component::Normal(n) if !n.as_encoded_bytes().starts_with(b"."))),
        Missing("File unavailable.")
    );
    let ext = relative
        .extension()
        .and_then(|s| s.to_str())
        .unwrap_or_default()
        .to_ascii_lowercase();
    let allowed = [
        "mp4", "m4v", "webm", "mov", "mkv", "3gp", "ogv", "mp3", "wav", "m4a", "ogg", "aac",
        "flac", "opus", "oga", "weba", "png", "jpg", "jpeg", "webp", "gif", "avif", "bmp", "apng",
        "jfif", "svg", "pdf", "txt", "docx", "xlsx", "pptx", "csv", "md", "html", "htm",
    ];
    ensure!(
        allowed.contains(&ext.as_str()),
        Missing("Unsupported file type.")
    );
    let path = fs::canonicalize(root)
        .await
        .context(Missing("Folder unavailable."))?
        .join(relative);
    ensure!(
        fs::canonicalize(&path).await.as_ref().ok() == Some(&path)
            && fs::metadata(&path).await?.is_file(),
        Missing("File missing or expired.")
    );
    Ok(path)
}

fn html(path: &Path) -> bool {
    path.extension()
        .and_then(|s| s.to_str())
        .is_some_and(|ext| ext.eq_ignore_ascii_case("html") || ext.eq_ignore_ascii_case("htm"))
}

impl Files {
    pub async fn prepare(
        &self,
        host: &Host,
        row: &Exchange,
        input: &Input,
        local: bool,
        mut device: Device,
    ) -> Result<Reply> {
        let path = resolve(host, row, &input.text, input.index).await?;
        ensure!(device.allowed(), "Device disconnected.");
        if input.action == Action::OpenFile {
            ensure!(!html(&path), "Preview this page in Agent.");
            ensure!(local, "Open this file from the host browser.");
            ensure!(
                fs::metadata(&path).await?.permissions().mode() & 0o111 == 0,
                "Cannot open an executable."
            );
            let app = if cfg!(target_os = "macos") {
                "open"
            } else {
                "xdg-open"
            };
            let status = Command::new(app).arg(&path).status().await?;
            ensure!(status.success(), "No application could open this file.");
            return Ok(Reply::Empty {});
        }
        let size = tokio::time::timeout(Duration::from_secs(8), fs::File::open(&path))
            .await
            .context("File access timed out. Check for a permission prompt on the host.")?
            .context("Agent could not read this file. Check folder permissions on the host.")?
            .metadata()
            .await?
            .len();
        let file = path.file_name().context("Missing file name.")?;
        let name = Path::new(row.files.get(input.index).map_or("", String::as_str));
        let name = if input.text.is_empty() && name.extension() == path.extension() {
            name.file_name().unwrap_or(file)
        } else {
            file
        };
        let id = Uuid::new_v4();
        let result = Reply::File {
            url: format!("/files/{id}"),
            name: name.to_string_lossy().into_owned(),
            local,
            mac: cfg!(target_os = "macos"),
            size,
        };
        let mut grants = self.0.lock();
        grants.retain(|_, g| g.created.elapsed() < LIFE);
        if grants.len() >= 128 {
            grants.shift_remove_index(0);
        }
        grants.insert(
            id,
            Grant {
                path,
                device,
                created: Instant::now(),
            },
        );
        Ok(result)
    }

    pub async fn serve(&self, req: Request) -> Result<Response> {
        let id = Uuid::parse_str(&req.uri().path()["/files/".len()..])
            .context(Missing("File unavailable."))?;
        let path = {
            let mut grants = self.0.lock();
            let grant = grants.get_mut(&id).context(Missing("File unavailable."))?;
            ensure!(
                grant.created.elapsed() < LIFE && grant.device.allowed(),
                Missing("File link expired.")
            );
            grant.path.clone()
        };
        ensure!(
            fs::canonicalize(&path).await.as_ref().ok() == Some(&path),
            Missing("File unavailable.")
        );
        let query = req.uri().query();
        let preview = html(&path) && matches!(query, Some("preview" | "visualize"));
        let mut response = if preview && query == Some("visualize") {
            ensure!(
                fs::metadata(&path).await?.len() <= 1024 * 1024,
                "Visualization too large."
            );
            let fragment = fs::read_to_string(&path).await?;
            format!("{}{fragment}", include_str!("visualization.html")).into_response()
        } else {
            ServeFile::new(path).try_call(req).await?.into_response()
        };
        let headers = response.headers_mut();
        let policy = if preview {
            headers.insert(
                header::CONTENT_TYPE,
                HeaderValue::from_static("text/html; charset=utf-8"),
            );
            headers.insert(
                header::X_FRAME_OPTIONS,
                HeaderValue::from_static("SAMEORIGIN"),
            );
            "sandbox allow-scripts; default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src data: blob:; font-src data:; base-uri 'none'; form-action 'none'; frame-ancestors 'self'"
        } else {
            "default-src 'none'; sandbox"
        };
        headers.insert(
            header::CONTENT_SECURITY_POLICY,
            HeaderValue::from_static(policy),
        );
        headers.insert(
            "cross-origin-resource-policy",
            HeaderValue::from_static("same-origin"),
        );
        Ok(response)
    }
}
