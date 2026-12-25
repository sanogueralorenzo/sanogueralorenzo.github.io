use crate::{
    agent,
    github::Github,
    pairing::{Pairing, equal, valid_origin},
    slack::Slack,
};
use axum::{
    Json, Router,
    body::{Body, to_bytes},
    extract::{
        State, WebSocketUpgrade,
        ws::{Message, WebSocket},
    },
    http::{HeaderMap, Method, Request, StatusCode},
    response::{IntoResponse, Response},
    routing::get,
};
use base64::{Engine, engine::general_purpose::STANDARD};
use serde_json::{Value, json};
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
fn response(status: StatusCode, value: Value) -> Response {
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
    fn health(&self) -> Value {
        let mut integrations = json!({});
        if let Some(slack) = &self.slack {
            integrations["slack"] = json!({"error":slack.error()});
        }
        if let Some(github) = &self.github {
            integrations["github"] = github.health();
        }
        json!({"service":"agent-bridge","pid":std::process::id(),"paired":self.pairing.is_paired(),"integrations":integrations})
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
        Ok(value) => response(StatusCode::OK, value),
        Err((status, message)) => response(status, json!({"error":message})),
    }
}
async fn dispatch(app: &Arc<App>, request: Request<Body>) -> ApiResult<Value> {
    let (headers, method, path) = (
        request.headers().clone(),
        request.method().clone(),
        request.uri().to_string(),
    );
    app.check_host(&headers)?;
    if path == "/health" && method == Method::GET {
        return Ok(app.health());
    }
    let origin = header(&headers, "x-agent-bridge-origin");
    if headers.contains_key("origin") && header(&headers, "origin") != origin {
        return Err((StatusCode::FORBIDDEN, "Origin mismatch"));
    }
    if !valid_origin(origin) {
        return Err((StatusCode::FORBIDDEN, "Extension origin required"));
    }
    let body = if method == Method::POST {
        if header(&headers, "content-type")
            .split(';')
            .next()
            .unwrap_or("")
            .trim()
            != "application/json"
        {
            return Err((StatusCode::UNSUPPORTED_MEDIA_TYPE, "JSON required"));
        }
        let length: usize = header(&headers, "content-length")
            .parse()
            .map_err(|_| (StatusCode::PAYLOAD_TOO_LARGE, "Invalid request size"))?;
        if !(1..=2 * 1024 * 1024).contains(&length) {
            return Err((StatusCode::PAYLOAD_TOO_LARGE, "Invalid request size"));
        }
        let bytes = timeout(
            Duration::from_secs(5),
            to_bytes(request.into_body(), 2 * 1024 * 1024),
        )
        .await
        .map_err(|_| fail("Request timed out"))?
        .map_err(|_| fail("Invalid body"))?;
        if bytes.len() != length {
            return Err(fail("Invalid body length"));
        }
        let body: Value = serde_json::from_slice(&bytes).map_err(|_| fail("Invalid JSON"))?;
        if !body.is_object() {
            return Err(fail("Object required"));
        }
        body
    } else {
        Value::Null
    };
    if path == "/pair" && method == Method::POST {
        return app.pairing.redeem(origin.into(), &body);
    }
    if !app
        .pairing
        .authenticated(origin, header(&headers, "authorization"))
    {
        return Err((
            StatusCode::FORBIDDEN,
            "Extension pairing expired. Run agent integrations stop, then agent integrations start, then open the extension popup.",
        ));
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
        return Ok(json!({"ready":ready,"detail":detail}));
    }
    if method == Method::POST && path == "/github/published" {
        return if let Some(github) = &app.github {
            github.submit(body)
        } else {
            Ok(json!({"accepted":false}))
        };
    }
    let path = path
        .strip_prefix("/slack/")
        .ok_or((StatusCode::NOT_FOUND, "Unknown hook"))?;
    if method == Method::GET && path == "status" {
        return Ok(json!({"ok":app.slack.is_some()}));
    }
    app.slack
        .as_ref()
        .ok_or((StatusCode::NOT_FOUND, "Slack is not configured"))?
        .request(method, &format!("/{path}"), body)
}

async fn events(
    State(app): State<Arc<App>>,
    headers: HeaderMap,
    upgrade: Result<WebSocketUpgrade, axum::extract::ws::rejection::WebSocketUpgradeRejection>,
) -> Response {
    if let Err((status, message)) = app.check_host(&headers) {
        return response(status, json!({"error":message}));
    }
    let origin = header(&headers, "origin");
    let Some((token, rotated)) = app.pairing.stream(origin) else {
        return response(
            StatusCode::FORBIDDEN,
            json!({"error":"Paired extension required"}),
        );
    };
    if !STANDARD
        .decode(header(&headers, "sec-websocket-key"))
        .is_ok_and(|key| key.len() == 16)
    {
        return response(
            StatusCode::BAD_REQUEST,
            json!({"error":"Invalid event upgrade"}),
        );
    }
    let Ok(upgrade) = upgrade else {
        return response(
            StatusCode::BAD_REQUEST,
            json!({"error":"Invalid event upgrade"}),
        );
    };
    upgrade
        .max_frame_size(4096)
        .max_message_size(4096)
        .on_upgrade(move |socket| stream(socket, app, token, rotated))
}
async fn send(socket: &mut WebSocket, value: Value) -> bool {
    timeout(
        Duration::from_secs(5),
        socket.send(Message::Text(value.to_string().into())),
    )
    .await
    .is_ok_and(|v| v.is_ok())
}
async fn stream(
    mut socket: WebSocket,
    app: Arc<App>,
    token: String,
    mut rotated: watch::Receiver<u64>,
) {
    let Ok(Some(Ok(Message::Text(auth)))) = timeout(Duration::from_secs(5), socket.recv()).await
    else {
        return;
    };
    let Ok(auth) = serde_json::from_str::<Value>(&auth) else {
        return;
    };
    if auth["type"] != "authenticate" || !auth["token"].as_str().is_some_and(|t| equal(t, &token)) {
        return;
    }
    let mut closing = app.closing.subscribe();
    if rotated.has_changed().unwrap_or(true) || *closing.borrow() {
        return;
    }
    let Some(slack) = &app.slack else { return };
    let mut events = slack.events();
    if !send(&mut socket, slack.settings()).await {
        return;
    }
    loop {
        tokio::select! {
            biased;
            _=closing.changed()=>break,
            _=rotated.changed()=>break,
            message=timeout(Duration::from_secs(45),socket.recv())=>{
                match message{
                    Ok(Some(Ok(Message::Text(text))))=>{
                        if serde_json::from_str::<Value>(&text).ok()!=Some(json!({"type":"ping"})){break;}
                        if !send(&mut socket,json!({"type":"pong"})).await{break;}
                    }
                    Ok(Some(Ok(Message::Ping(data))))=>{
                        if !timeout(Duration::from_secs(5),socket.send(Message::Pong(data))).await.is_ok_and(|v|v.is_ok()){break;}
                    }
                    Ok(Some(Ok(Message::Pong(_))))=>{},
                    _=>break,
                }
            }
            event=events.recv()=>{
                let Ok(event)=event else{break;};
                if !send(&mut socket,event).await{break;}
            }
        }
    }
}
pub async fn serve(home: PathBuf, port: u16, ttl: Duration) -> Result<(), String> {
    let owner = File::options()
        .create(true)
        .append(true)
        .open(home.join("sessions.lock"))
        .map_err(|_| "Cannot open private state")?;
    owner
        .try_lock()
        .map_err(|_| "Agent is already running for this data folder")?;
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
