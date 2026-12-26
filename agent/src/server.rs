mod files;
mod input;
use crate::{Host, Missing, dictation, mock::Panel, sharing::MEDIA_MB};
use anyhow::{Context, Result};
use axum::{
    Json, Router,
    body::{Body, to_bytes},
    extract::{Request, State},
    http::{HeaderMap, HeaderValue, Method, StatusCode, header},
    middleware::{self, Next},
    response::{IntoResponse, Response},
};
use futures_util::StreamExt;
pub use input::{Action, Input};
use serde_json::json;
use std::{sync::Arc, time::Duration};

#[derive(Clone)]
struct App {
    host: Arc<Host>,
    panel: Option<Panel>,
    files: Arc<files::Files>,
}

pub fn router(host: Arc<Host>, panel: Option<Panel>) -> Router {
    Router::new()
        .fallback(handle)
        .with_state(App {
            host,
            panel,
            files: Default::default(),
        })
        .layer(middleware::from_fn(headers))
}

pub async fn headers(req: Request, next: Next) -> Response {
    let mut res = next.run(req).await;
    let headers = res.headers_mut();
    headers.insert(
        header::X_CONTENT_TYPE_OPTIONS,
        HeaderValue::from_static("nosniff"),
    );
    headers.insert(header::X_FRAME_OPTIONS, HeaderValue::from_static("DENY"));
    headers.insert(
        header::REFERRER_POLICY,
        HeaderValue::from_static("no-referrer"),
    );
    headers
        .entry(header::CACHE_CONTROL)
        .or_insert(HeaderValue::from_static("no-store"));
    res
}

async fn handle(State(app): State<App>, req: Request) -> Response {
    match dispatch(app, req).await {
        Ok(res) => res,
        Err(e) => {
            let status = if e.is::<Missing>() {
                StatusCode::NOT_FOUND
            } else {
                StatusCode::BAD_REQUEST
            };
            (
                status,
                Json(json!({"error":e.to_string().chars().take(350).collect::<String>()})),
            )
                .into_response()
        }
    }
}

fn content_type(headers: &HeaderMap) -> &str {
    headers
        .get(header::CONTENT_TYPE)
        .and_then(|s| s.to_str().ok())
        .unwrap_or_default()
        .split(';')
        .next()
        .unwrap_or_default()
}

async fn dispatch(app: App, req: Request) -> Result<Response> {
    let path = req.uri().path();
    let host = app.host;
    if matches!(*req.method(), Method::GET | Method::HEAD) && path.starts_with("/files/") {
        return app.files.serve(req).await;
    }
    if req.method() == Method::GET {
        return Ok(asset(path));
    }
    if req.method() != Method::POST || !matches!(path, "/api" | "/dictate") {
        return Ok(StatusCode::NOT_FOUND.into_response());
    }
    let headers = req.headers();
    if let Some(origin) = headers.get(header::ORIGIN) {
        let name = headers
            .get(header::HOST)
            .and_then(|s| s.to_str().ok())
            .unwrap_or_default();
        let origin = origin.to_str().unwrap_or_default();
        let addr = name.split(':').next().unwrap_or_default();
        if !(origin == format!("https://{name}")
            || matches!(addr, "localhost" | "127.0.0.1") && origin == format!("http://{name}"))
        {
            return Ok(StatusCode::FORBIDDEN.into_response());
        }
    }
    let local = files::local(headers);
    let token = headers
        .get(header::AUTHORIZATION)
        .and_then(|s| s.to_str().ok()?.strip_prefix("Bearer "))
        .unwrap_or_default()
        .to_owned();
    let mut device = host.access.device(&token);
    let paired = device.allowed();
    let mime = content_type(headers);
    if path == "/dictate" {
        if !paired {
            return Ok(StatusCode::UNAUTHORIZED.into_response());
        }
        let mime = mime.to_owned();
        let audio = to_bytes(req.into_body(), 12 * 1024 * 1024)
            .await
            .context("Recording too large.")?;
        if app.panel.is_some() {
            anyhow::ensure!(!audio.is_empty(), "No recording received.");
            return Ok(Json(json!({"text":"Mock dictation"})).into_response());
        }
        return Ok(
            Json(dictation::transcribe(&host.codex["codex"], &mime, audio).await?).into_response(),
        );
    }
    if mime != "application/json" {
        return Ok(StatusCode::UNSUPPORTED_MEDIA_TYPE.into_response());
    }
    let limit = if paired {
        (MEDIA_MB * 4 / 3 + 1) * 1024 * 1024
    } else {
        16384
    };
    let bytes = tokio::time::timeout(Duration::from_secs(90), to_bytes(req.into_body(), limit))
        .await?
        .context("Request too large.")?;
    let input: Input = serde_json::from_slice(&bytes)?;
    drop(bytes);
    if input.action == Action::Pair {
        return Ok(match host.access.pair(&input.code)? {
            Some(token) => Json(json!({"token":token})).into_response(),
            None => (
                StatusCode::UNAUTHORIZED,
                Json(json!({"error":"Link expired or already used. Create a new link."})),
            )
                .into_response(),
        });
    }
    let unauthorized = || {
        (
            StatusCode::UNAUTHORIZED,
            Json(json!({"error":"Pair this device again."})),
        )
            .into_response()
    };
    if !paired || !device.allowed() {
        return Ok(unauthorized());
    }
    if input.action == Action::Disconnect {
        host.access.revoke(Some(&token))?;
        return Ok(Json(json!({})).into_response());
    }
    if input.action == Action::Voice {
        anyhow::ensure!(
            app.panel.is_none(),
            "Live voice requires a signed-in Codex host."
        );
        return crate::voice::web(
            host,
            device,
            input.key,
            input.sdp.context("Missing voice offer.")?,
        )
        .await;
    }
    if matches!(input.action, Action::Watch) {
        let updates = host.clone().updates();
        let mut connection = app.panel.map(|p| p.connect());
        let body = async_stream::stream! {
            tokio::pin!(updates);
            loop {
                let next = if let Some(c) = &mut connection {
                    tokio::select! {
                        item = updates.next() => item,
                        _ = c.disconnect.changed() => break,
                    }
                } else {
                    updates.next().await
                };
                let Some(line) = next else { break };
                if !device.allowed() { break }
                yield line.map_err(std::io::Error::other);
            }
        };
        return Ok((
            [(header::CONTENT_TYPE, "application/x-ndjson")],
            Body::from_stream(body),
        )
            .into_response());
    }
    let response = match input.action {
        Action::Notifications => host.access.push_settings(&device)?,
        Action::Subscribe => {
            host.access.subscribe(&mut device, input.subscription)?;
            json!({})
        }
        Action::File | Action::OpenFile => {
            let row = host.reference(&input.key).await?;
            app.files
                .prepare(&host, &row, &input, local, host.access.device(&token))
                .await?
        }
        Action::Message => {
            let row = host.reference(&input.key).await?;
            json!({"text":row.text,"answer":row.answer})
        }
        Action::Image => {
            let row = host.message(&input.key).await?;
            let image = row.images.get(input.index).context("Image unavailable.")?;
            let (provider, id) = row.key.split_once(':').context("Missing provider.")?;
            let api = host.codex.get(provider).context("Provider unavailable.")?;
            json!({"url":api.image(id,&row.turn,image).await?})
        }
        Action::History => host.history(&input.before).await?,
        Action::Directory => host.directory(input.since).await,
        Action::Chat => host.chat(&input.key).await?,
        Action::Pin => host.pin(&input.key, input.allow).await?,
        _ => host.handle(input).await?,
    };
    Ok(if device.allowed() {
        Json(response).into_response()
    } else {
        unauthorized()
    })
}

fn asset(path: &str) -> Response {
    macro_rules! file {
        ($name:literal, $mime:literal) => {
            ($mime, include_bytes!(concat!("../web/", $name)).as_slice())
        };
    }
    let (mime, data) = match path {
        "/" => file!("index.html", "text/html; charset=utf-8"),
        "/app.js" => file!("dist/app.js", "text/javascript"),
        "/highlight.js" => file!("dist/highlight.js", "text/javascript"),
        "/app.css" => file!("app.css", "text/css"),
        "/sw.js" => file!("sw.js", "text/javascript"),
        "/manifest.webmanifest" => file!("manifest.webmanifest", "application/manifest+json"),
        "/serif.ttf" => file!("serif.ttf", "font/ttf"),
        "/icon.svg" => file!("icon.svg", "image/svg+xml"),
        "/180.png" => file!("180.png", "image/png"),
        "/192.png" => file!("192.png", "image/png"),
        "/512.png" => file!("512.png", "image/png"),
        _ => return StatusCode::NOT_FOUND.into_response(),
    };
    ([(header::CONTENT_TYPE,mime),(header::CACHE_CONTROL,"no-cache"),(header::CONTENT_SECURITY_POLICY,"default-src 'self'; img-src 'self' blob: data: https:; media-src 'self' blob:; object-src 'none'; frame-ancestors 'none'; base-uri 'none'")],data).into_response()
}
