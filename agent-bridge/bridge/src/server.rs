use crate::{
    agent,
    github::Github,
    pairing::{Pairing, valid_origin},
    slack::Slack,
};
use axum::{
    Json, Router,
    body::{Body, to_bytes},
    extract::{State, WebSocketUpgrade},
    http::{HeaderMap, Method, Request, StatusCode},
    response::{IntoResponse, Response},
    routing::get,
};
use base64::{Engine, engine::general_purpose::STANDARD};
use serde::{Deserialize, Serialize, de::DeserializeOwned};
use std::{fs::File, io::Write, path::PathBuf, sync::Arc, time::Duration};
use tokio::{net::TcpListener, sync::watch, time::timeout};

pub struct App {
    slack: Option<Slack>,
    github: Option<Github>,
    host: String,
    pairing: Arc<Pairing>,
    closing: watch::Sender<bool>,
}
pub(crate) type ApiResult<T> = Result<T, (StatusCode, &'static str)>;
pub(crate) fn fail(message: &'static str) -> (StatusCode, &'static str) {
    (StatusCode::BAD_REQUEST, message)
}
#[derive(Serialize)]
struct Failure {
    error: &'static str,
}
#[derive(Serialize)]
struct Health {
    service: &'static str,
    pid: u32,
    paired: bool,
    integrations: Integrations,
}
#[derive(Serialize)]
struct Integrations {
    #[serde(skip_serializing_if = "Option::is_none")]
    slack: Option<crate::slack::Health>,
    #[serde(skip_serializing_if = "Option::is_none")]
    github: Option<crate::github::Health>,
}
#[derive(Serialize)]
pub(crate) struct Ack {
    pub ok: bool,
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Pair {
    code: String,
}

pub(crate) fn decode<T: DeserializeOwned>(bytes: &[u8]) -> ApiResult<T> {
    if bytes.iter().find(|b| !b.is_ascii_whitespace()) != Some(&b'{') {
        return Err(fail("Object required"));
    }
    serde_json::from_slice(bytes).map_err(|_| fail("Invalid request"))
}
pub(crate) fn ok(value: impl Serialize) -> Response {
    response(StatusCode::OK, value)
}
fn response(status: StatusCode, value: impl Serialize) -> Response {
    let mut r = (status, Json(value)).into_response();
    r.headers_mut()
        .insert("cache-control", "no-store".parse().unwrap());
    r.headers_mut()
        .insert("x-content-type-options", "nosniff".parse().unwrap());
    r
}
fn header<'a>(headers: &'a HeaderMap, name: &str) -> &'a str {
    headers
        .get(name)
        .and_then(|v| v.to_str().ok())
        .unwrap_or("")
}
impl App {
    pub async fn start(
        home: PathBuf,
        port: u16,
        ttl: Duration,
    ) -> Result<(Arc<Self>, TcpListener), String> {
        let commands = agent::load_commands(&home)?;
        let slack = Slack::new(&home, commands.clone())?;
        let github = Github::new(&home, commands)?;
        if slack.is_none() && github.is_none() {
            return Err(format!(
                "Configure at least one Slack project in {} or GitHub repository in {}.",
                home.join("integrations/slack/config.json").display(),
                home.join("integrations/github/config.json").display()
            ));
        }
        let listener = TcpListener::bind(("127.0.0.1", port))
            .await
            .map_err(|_| "Cannot bind loopback bridge")?;
        let host = listener
            .local_addr()
            .map_err(|_| "Cannot read bridge address")?
            .to_string();
        let (closing, _) = watch::channel(false);
        let pairing = Pairing::start(&home, ttl, closing.subscribe())?;
        Ok((
            Arc::new(Self {
                slack,
                github,
                host,
                pairing,
                closing,
            }),
            listener,
        ))
    }
    fn check_host(&self, headers: &HeaderMap) -> ApiResult<()> {
        if header(headers, "host") != self.host {
            return Err((StatusCode::FORBIDDEN, "Loopback host required"));
        }
        Ok(())
    }
    fn health(&self) -> Health {
        Health {
            service: "agent-bridge",
            pid: std::process::id(),
            paired: self.pairing.is_paired(),
            integrations: Integrations {
                slack: self.slack.as_ref().map(Slack::health),
                github: self.github.as_ref().map(Github::health),
            },
        }
    }
    pub fn address(&self) -> &str {
        &self.host
    }
    pub async fn shutdown(&self) {
        self.closing.send_replace(true);
        self.pairing.clear();
        let slack = async {
            if let Some(slack) = &self.slack {
                slack.close().await;
            }
        };
        let github = async {
            if let Some(github) = &self.github {
                github.close().await;
            }
        };
        tokio::join!(slack, github);
    }
}
async fn api(State(app): State<Arc<App>>, request: Request<Body>) -> Response {
    match dispatch(&app, request).await {
        Ok(value) => value,
        Err((status, message)) => response(status, Failure { error: message }),
    }
}
async fn dispatch(app: &Arc<App>, request: Request<Body>) -> ApiResult<Response> {
    let (parts, input) = request.into_parts();
    let headers = &parts.headers;
    let method = parts.method;
    let path = parts.uri.path();
    app.check_host(headers)?;
    if parts.uri.query().is_some() {
        return Err(fail("Unexpected query"));
    }
    if path == "/health" && method == Method::GET {
        return Ok(ok(app.health()));
    }
    let origin = header(headers, "x-agent-bridge-origin");
    if headers.contains_key("origin") && header(headers, "origin") != origin {
        return Err((StatusCode::FORBIDDEN, "Origin mismatch"));
    }
    if !valid_origin(origin) {
        return Err((StatusCode::FORBIDDEN, "Extension origin required"));
    }
    let pairing = path == "/pair" && method == Method::POST;
    let authorized = || {
        pairing
            || app
                .pairing
                .authenticated(origin, header(headers, "authorization"))
    };
    if !authorized() {
        return Err((
            StatusCode::FORBIDDEN,
            "Extension pairing expired. Run agent-bridge stop, then agent-bridge start, then open the extension popup.",
        ));
    }
    let body = if method == Method::POST {
        if header(headers, "content-type")
            .split(';')
            .next()
            .unwrap_or("")
            .trim()
            != "application/json"
        {
            return Err((StatusCode::UNSUPPORTED_MEDIA_TYPE, "JSON required"));
        }
        let length: usize = header(headers, "content-length")
            .parse()
            .map_err(|_| (StatusCode::PAYLOAD_TOO_LARGE, "Invalid request size"))?;
        if !(1..=2 * 1024 * 1024).contains(&length) {
            return Err((StatusCode::PAYLOAD_TOO_LARGE, "Invalid request size"));
        }
        let bytes = timeout(Duration::from_secs(5), to_bytes(input, 2 * 1024 * 1024))
            .await
            .map_err(|_| fail("Request timed out"))?
            .map_err(|_| fail("Invalid body"))?;
        if !authorized() {
            return Err((StatusCode::FORBIDDEN, "Pairing changed"));
        }
        if bytes.len() != length {
            return Err(fail("Invalid body length"));
        }
        bytes
    } else {
        Default::default()
    };
    if pairing {
        let pair: Pair = decode(&body)?;
        return app.pairing.redeem(origin.into(), &pair.code).map(ok);
    }
    if method == Method::GET && path == "/github/status" {
        let (ready, detail) = match &app.github {
            Some(github) if github.login_ready().await => (true, "Ready"),
            Some(_) => (
                false,
                "GitHub login could not be verified. Run gh auth status.",
            ),
            None => (false, "Configure a GitHub repository to get started."),
        };
        #[derive(Serialize)]
        struct Status {
            ready: bool,
            detail: &'static str,
        }
        return Ok(ok(Status { ready, detail }));
    }
    if method == Method::POST && path == "/github/published" {
        #[derive(Serialize)]
        struct Publication {
            accepted: bool,
        }
        let accepted = match &app.github {
            Some(github) => github.submit(&body)?,
            None => false,
        };
        return Ok(ok(Publication { accepted }));
    }
    let path = path
        .strip_prefix("/slack")
        .filter(|p| p.starts_with('/'))
        .ok_or((StatusCode::NOT_FOUND, "Unknown hook"))?;
    if method == Method::GET && path == "/status" {
        return Ok(ok(Ack {
            ok: app.slack.is_some(),
        }));
    }
    app.slack
        .as_ref()
        .ok_or((StatusCode::NOT_FOUND, "Slack is not configured"))?
        .request(method, path, &body)
}

async fn events(
    State(app): State<Arc<App>>,
    headers: HeaderMap,
    upgrade: Result<WebSocketUpgrade, axum::extract::ws::rejection::WebSocketUpgradeRejection>,
) -> Response {
    if let Err((status, message)) = app.check_host(&headers) {
        return response(status, Failure { error: message });
    }
    let origin = header(&headers, "origin");
    let Some((token, rotated)) = app.pairing.stream(origin) else {
        return response(
            StatusCode::FORBIDDEN,
            Failure {
                error: "Paired extension required",
            },
        );
    };
    if !STANDARD
        .decode(header(&headers, "sec-websocket-key"))
        .is_ok_and(|key| key.len() == 16)
    {
        return response(
            StatusCode::BAD_REQUEST,
            Failure {
                error: "Invalid event upgrade",
            },
        );
    }
    let Ok(upgrade) = upgrade else {
        return response(
            StatusCode::BAD_REQUEST,
            Failure {
                error: "Invalid event upgrade",
            },
        );
    };
    upgrade
        .max_frame_size(4096)
        .max_message_size(4096)
        .on_upgrade(move |socket| async move {
            if let Some(slack) = &app.slack {
                crate::slack::events::stream(
                    socket,
                    slack,
                    app.closing.subscribe(),
                    token,
                    rotated,
                )
                .await;
            }
        })
}
pub async fn serve(home: PathBuf, port: u16, ttl: Duration) -> Result<(), String> {
    let owner = File::options()
        .create(true)
        .append(true)
        .open(home.join("sessions.lock"))
        .map_err(|_| "Cannot open private state")?;
    owner
        .try_lock()
        .map_err(|_| "Agent Bridge is already running for this data folder")?;
    let (app, listener) = App::start(home, port, ttl).await?;
    let router = Router::new()
        .route("/slack/events", get(events))
        .fallback(api)
        .with_state(app.clone());
    println!("READY {}", app.address());
    std::io::stdout()
        .flush()
        .map_err(|_| "Cannot report readiness")?;
    let shutdown = async move {
        let mut terminate =
            tokio::signal::unix::signal(tokio::signal::unix::SignalKind::terminate())
                .expect("SIGTERM handler");
        tokio::select! {_=terminate.recv()=>{},_=tokio::signal::ctrl_c()=>{}}
        app.shutdown().await;
    };
    axum::serve(listener, router)
        .with_graceful_shutdown(shutdown)
        .await
        .map_err(|_| "Bridge transport failed".into())
}
