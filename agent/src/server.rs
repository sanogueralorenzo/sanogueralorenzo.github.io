mod assets;
mod files;
mod input;
mod reply;
use crate::{Host, Missing, mock::Panel, sharing::MEDIA_MB, voice};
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
pub use reply::Reply;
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
                Json(Reply::Error {
                    error: e.to_string().chars().take(350).collect(),
                }),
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
        return Ok(assets::serve(path, req.headers()));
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
            return Ok(Json(Reply::Text {
                text: "Mock dictation".into(),
            })
            .into_response());
        }
        return Ok(
            Json(voice::transcribe(&host.codex["codex"], &mime, audio).await?).into_response(),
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
            Some(token) => Json(Reply::Token { token }).into_response(),
            None => (
                StatusCode::UNAUTHORIZED,
                Json(Reply::Error {
                    error: "Link expired or already used. Create a new link.".into(),
                }),
            )
                .into_response(),
        });
    }
    let unauthorized = || {
        (
            StatusCode::UNAUTHORIZED,
            Json(Reply::Error {
                error: "Pair this device again.".into(),
            }),
        )
            .into_response()
    };
    if !paired || !device.allowed() {
        return Ok(unauthorized());
    }
    if input.action == Action::Disconnect {
        host.access.revoke(Some(&token))?;
        return Ok(Json(Reply::Empty {}).into_response());
    }
    if input.action == Action::Voice {
        anyhow::ensure!(
            app.panel.is_none(),
            "Live voice requires a signed-in Codex host."
        );
        return voice::web(
            host,
            device,
            input.key,
            input.route,
            input.sdp.context("Missing voice offer.")?,
        )
        .await;
    }
    if matches!(input.action, Action::Watch) {
        let updates = host.clone().updates(input.session);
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
            [
                ("content-type", "application/x-ndjson"),
                ("x-agent-ui", assets::VERSION.as_str()),
            ],
            Body::from_stream(body),
        )
            .into_response());
    }
    let response = match input.action {
        Action::Notifications => Json(host.access.push_settings(&device)?).into_response(),
        Action::Subscribe => {
            host.access.subscribe(&mut device, input.subscription)?;
            Json(Reply::Empty {}).into_response()
        }
        Action::File | Action::OpenFile => {
            let row = host.reference(&input.key).await?;
            Json(
                app.files
                    .prepare(&host, &row, &input, local, host.access.device(&token))
                    .await?,
            )
            .into_response()
        }
        Action::Progress => Json(host.progress(&input.key).await?).into_response(),
        Action::Message => {
            let row = host.reference(&input.key).await?;
            host.message_response(&row)?
        }
        Action::Image => {
            let row = host.message(&input.key).await?;
            let image = row
                .body()
                .images
                .get(input.index)
                .context("Image unavailable.")?;
            let (provider, id) = row.key.split_once(':').context("Missing provider.")?;
            let api = host.codex.get(provider).context("Provider unavailable.")?;
            Json(Reply::Image {
                url: api.image(id, &row.turn, image).await?,
            })
            .into_response()
        }
        Action::Older => host.older(&input.before, &input.sessions).await?,
        Action::History => host.history(&input.before, input.limit).await?,
        Action::Directory | Action::Archived => Json(
            host.directory(input.since, input.action == Action::Archived)
                .await,
        )
        .into_response(),
        Action::Pin => Json(Reply::Pins {
            pins: host.pin(&input.key, input.allow).await?,
        })
        .into_response(),
        _ => Json(host.handle(input).await?).into_response(),
    };
    Ok(if device.allowed() {
        response
    } else {
        unauthorized()
    })
}
