#[cfg(feature = "ui")]
mod assets;
mod feed;
mod files;
mod input;
mod reply;
mod selection;
#[cfg(feature = "browser")]
use crate::push;
use crate::{Access, voice};
use agent_engine::{Engine, MEDIA_MB};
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
use std::{path::PathBuf, sync::Arc, time::Duration};

pub struct Host {
    pub engine: Arc<Engine>,
    pub access: Access,
    computer: String,
    selections: selection::Selections,
}

impl Host {
    #[cfg(feature = "browser")]
    pub fn new(home: PathBuf, socket: Option<PathBuf>) -> Result<Arc<Self>> {
        let access = Access::new(&home)?;
        let isolated = socket.is_some();
        let engine = Engine::new(home, socket)?;
        if !isolated {
            push::start(access.clone(), engine.events());
        }
        Self::build(engine, access)
    }

    pub fn native(home: PathBuf, token: &str) -> Result<Arc<Self>> {
        let access = Access::native(&home, token)?;
        Self::build(Engine::new(home, None)?, access)
    }

    fn build(engine: Arc<Engine>, access: Access) -> Result<Arc<Self>> {
        let computer = hostname::get()?
            .to_string_lossy()
            .split('.')
            .next()
            .unwrap_or_default()
            .to_owned();
        Ok(Arc::new(Self {
            selections: selection::Selections::new(&access.storage.dir)?,
            engine,
            access,
            computer,
        }))
    }
}

pub type Monitor = Arc<dyn Fn() -> (tokio::sync::watch::Receiver<()>, Box<dyn Send>) + Send + Sync>;

#[derive(Clone)]
struct App {
    host: Arc<Host>,
    monitor: Option<Monitor>,
    files: Arc<files::Files>,
}

pub fn router(host: Arc<Host>, monitor: Option<Monitor>) -> Router {
    Router::new()
        .fallback(handle)
        .with_state(App {
            host,
            monitor,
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
    headers
        .entry(header::X_FRAME_OPTIONS)
        .or_insert(HeaderValue::from_static("DENY"));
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
            let status = if e.is::<files::Missing>() {
                StatusCode::NOT_FOUND
            } else {
                StatusCode::BAD_REQUEST
            };
            (status, Json(Reply::error(&e))).into_response()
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
    #[cfg(feature = "ui")]
    if req.method() == Method::GET {
        return Ok(assets::serve(path, req.headers()));
    }
    if req.method() != Method::POST || !matches!(path, "/api" | "/dictate" | "/events" | "/check") {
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
    let native = host.access.native.is_some();
    if matches!(path, "/events" | "/check") {
        if !paired || !native {
            return Ok(StatusCode::UNAUTHORIZED.into_response());
        }
        if path == "/check" {
            return Ok(StatusCode::NO_CONTENT.into_response());
        }
        return Ok(alerts(&host));
    }
    let mime = content_type(headers);
    if path == "/dictate" {
        if !paired {
            return Ok(StatusCode::UNAUTHORIZED.into_response());
        }
        let shorten = headers.get("x-voice-shorten").is_some_and(|v| v == "1");
        let mime = mime.to_owned();
        let audio = to_bytes(req.into_body(), 12 * 1024 * 1024)
            .await
            .context("Recording too large.")?;
        if app.monitor.is_some() {
            anyhow::ensure!(!audio.is_empty(), "No recording received.");
            return Ok(Json(Reply::Text {
                text: if shorten {
                    "Mock short"
                } else {
                    "Mock dictation"
                }
                .into(),
            })
            .into_response());
        }
        return Ok(Json(
            voice_core::transcribe(&mime, audio, shorten, |refresh| {
                host.engine.chatgpt_token(refresh)
            })
            .await?,
        )
        .into_response());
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
    if native
        && matches!(
            input.action,
            Action::Pair | Action::Disconnect | Action::Notifications | Action::Subscribe
        )
    {
        return Ok(StatusCode::FORBIDDEN.into_response());
    }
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
    #[cfg(feature = "browser")]
    if input.action == Action::Disconnect {
        host.access.revoke(Some(&token))?;
        return Ok(Json(Reply::Empty {}).into_response());
    }
    if input.action == Action::Voice {
        anyhow::ensure!(
            app.monitor.is_none(),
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
        let updates = host.clone().updates(input.session, input.select);
        let mut connection = app.monitor.map(|connect| connect());
        let body = async_stream::stream! {
            tokio::pin!(updates);
            loop {
                let next = if let Some((disconnect,_guard)) = &mut connection {
                    tokio::select! {
                        item = updates.next() => item,
                        _ = disconnect.changed() => break,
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
                #[cfg(feature = "ui")]
                ("x-agent-ui", assets::VERSION.as_str()),
            ],
            Body::from_stream(body),
        )
            .into_response());
    }
    let response = match input.action {
        #[cfg(feature = "browser")]
        Action::Notifications => Json(host.access.push_settings()?).into_response(),
        #[cfg(feature = "browser")]
        Action::Subscribe => {
            host.access.subscribe(
                &mut device,
                input.subscription.context("Missing subscription.")?,
            )?;
            Json(Reply::Empty {}).into_response()
        }
        Action::File | Action::OpenFile => {
            let row = host.engine.reference(&input.key).await?;
            Json(
                app.files
                    .prepare(&host, &row, &input, local, host.access.device(&token))
                    .await?,
            )
            .into_response()
        }
        Action::Progress => Json(host.engine.progress(&input.key).await?).into_response(),
        Action::Message => {
            let row = host.engine.reference(&input.key).await?;
            host.message_response(&row)?
        }
        Action::Image => Json(Reply::Image {
            url: host.engine.image(&input.key, input.index).await?,
        })
        .into_response(),
        Action::Older => host.older(&input.before, &input.sessions).await?,
        Action::History => host.history(&input.before, input.limit).await?,
        Action::Directory | Action::Archived => Json(
            host.directory(input.since, input.action == Action::Archived)
                .await,
        )
        .into_response(),
        Action::Pin => {
            let key = if input.allow {
                host.session_for(&input.key)?
            } else {
                input.key
            };
            host.engine.pin(&key, input.allow).await?;
            Json(Reply::Pins {
                pins: host
                    .engine
                    .read(|store| feed::shortcuts(store, &host.engine.config)),
            })
            .into_response()
        }
        _ => Json(host.handle(input).await?).into_response(),
    };
    Ok(if device.allowed() {
        response
    } else {
        unauthorized()
    })
}

fn alerts(host: &Host) -> Response {
    use agent_engine::EventKind;
    use tokio::sync::broadcast::error::RecvError;
    let mut events = host.engine.events();
    let body = async_stream::stream! {
        let mut heartbeat=tokio::time::interval(Duration::from_secs(25));
        loop {
            let line=tokio::select! {
                _=heartbeat.tick()=>String::new(),
                result=events.recv()=>{
                    let event=match result {
                        Ok(event)=>event,
                        Err(RecvError::Lagged(_))=>continue,
                        Err(RecvError::Closed)=>break,
                    };
                    let status=match event.kind {
                        EventKind::ApprovalRequested{..}=>"Approval needed",
                        EventKind::Completed=>"Finished",
                        EventKind::Failed(_)=>"Failed",
                        EventKind::Stopped=>continue,
                    };
                    serde_json::json!({"id":event.request,"session":event.session,"title":event.title,"status":status}).to_string()
                }
            };
            yield Ok::<_,std::convert::Infallible>(line+"\n");
        }
    };
    (
        [("content-type", "application/x-ndjson")],
        Body::from_stream(body),
    )
        .into_response()
}
