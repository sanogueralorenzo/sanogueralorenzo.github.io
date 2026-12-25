mod model;

use crate::{Host, config::Config, server, tailnet};
use anyhow::{Context, Result, bail, ensure};
use axum::{
    Json, Router,
    extract::{DefaultBodyLimit, Request, State},
    middleware::{self, Next},
    response::{Html, IntoResponse, Response},
    routing::{get, post},
};
use indexmap::IndexMap;
use parking_lot::Mutex;
use serde_json::{Value, json};
use std::{collections::VecDeque, convert::Infallible, fs, sync::Arc, time::Duration};
use tokio::{
    net::TcpListener,
    process::Command,
    signal::unix::{SignalKind, signal},
    sync::{oneshot, watch},
    time::sleep,
};

#[derive(Default)]
struct StateData {
    history: VecDeque<String>,
    connections: usize,
    requests: IndexMap<String, model::Request>,
    native: Option<(String, String)>,
}

#[derive(Clone)]
pub struct Panel {
    inner: Arc<Mutex<StateData>>,
    changed: watch::Sender<()>,
    disconnect: watch::Sender<()>,
    host: Arc<Host>,
    address: String,
}

pub struct Connection {
    panel: Panel,
    pub disconnect: watch::Receiver<()>,
}
impl Drop for Connection {
    fn drop(&mut self) {
        self.panel.inner.lock().connections -= 1;
        self.panel.update("Client disconnected");
    }
}

impl Panel {
    pub fn connect(&self) -> Connection {
        let disconnect = self.disconnect.subscribe();
        self.inner.lock().connections += 1;
        self.update("Client connected");
        Connection {
            panel: self.clone(),
            disconnect,
        }
    }
    fn update(&self, message: &str) {
        if !message.is_empty() {
            let mut state = self.inner.lock();
            state.history.push_front(message.into());
            state.history.truncate(12);
        }
        self.changed.send_replace(());
    }
    fn snapshot(&self) -> Value {
        let state = self.inner.lock();
        let requests: Vec<_> = state.requests.values().map(|r| &r.state).collect();
        json!({"requests":requests,"connections":state.connections,"native":state.native.is_some(),"history":state.history})
    }
    async fn command(&self, cmd: Value) -> Result<String> {
        let action = cmd["action"].as_str().unwrap_or_default();
        match action {
            "pair" => {
                if cmd["native"] == true {
                    let (url, pin) = self
                        .inner
                        .lock()
                        .native
                        .clone()
                        .context("Start the mock with --tailscale for a device link.")?;
                    return Ok(format!("{url}/#{}.{pin}", self.host.access.invite()?));
                }
                ensure!(
                    crate::web().join("index.html").is_file(),
                    "Build the web client with ./gradlew :shared:wasmJsBrowserDistribution"
                );
                return Ok(format!(
                    "http://{}/#{}",
                    self.address,
                    self.host.access.invite()?
                ));
            }
            "disconnect" => {
                self.disconnect.send_replace(());
            }
            _ => {
                let send = self
                    .inner
                    .lock()
                    .requests
                    .get(cmd["id"].as_str().unwrap_or_default())
                    .context("This request has ended.")?
                    .send
                    .clone();
                let (tx, rx) = oneshot::channel();
                self.update(action);
                send.send((cmd, tx))
                    .await
                    .map_err(|_| anyhow::anyhow!("This request has ended."))?;
                rx.await??;
            }
        }
        Ok(String::new())
    }
}

async fn control(State(panel): State<Panel>, Json(cmd): Json<Value>) -> Response {
    match panel.command(cmd).await {
        Ok(text) => text.into_response(),
        Err(e) => (axum::http::StatusCode::BAD_REQUEST, e.to_string()).into_response(),
    }
}
async fn events(State(panel): State<Panel>) -> Response {
    let mut changed = panel.changed.subscribe();
    let stream = async_stream::stream! {
        loop{
            changed.borrow_and_update();
            yield Ok::<_,Infallible>(format!("data: {}\n\n",panel.snapshot()));
            if changed.changed().await.is_err(){break}
        }
    };
    (
        [("content-type", "text/event-stream")],
        axum::body::Body::from_stream(stream),
    )
        .into_response()
}

async fn local(State(panel): State<Panel>, req: Request, next: Next) -> Response {
    let headers = req.headers();
    if headers.get("host").and_then(|s| s.to_str().ok()) != Some(&panel.address)
        || headers.get("origin").is_some_and(|v| {
            req.uri().path() == "/v1/responses" || *v != format!("http://{}", panel.address)
        })
    {
        return axum::http::StatusCode::FORBIDDEN.into_response();
    }
    next.run(req).await
}

pub async fn run(tailscale: bool) -> Result<()> {
    let dir = tempfile::Builder::new()
        .prefix("agent-remote-")
        .tempdir_in("/tmp")?;
    let home = dir.path().canonicalize()?;
    let socket = home.join("app.sock");
    let codex = home.join(".codex");
    fs::create_dir_all(codex.join("rules"))?;
    let listener = TcpListener::bind("127.0.0.1:0").await?;
    let address = listener.local_addr()?.to_string();
    fs::write(
        codex.join("config.toml"),
        format!(
            r#"model = "gpt-5"
model_provider = "mock"
sandbox_mode = "read-only"
approval_policy = "on-request"

[model_providers.mock]
name = "Local mock"
base_url = "http://{address}/v1"
wire_api = "responses"
request_max_retries = 0
stream_max_retries = 0
stream_idle_timeout_ms = 3600000
"#
        ),
    )?;
    fs::write(
        codex.join("rules/mock.rules"),
        "prefix_rule(pattern=[\"uname\", \"-s\"], decision=\"prompt\")\n",
    )?;
    let mut child = Command::new("codex")
        .args([
            "app-server",
            "--listen",
            &format!("unix://{}", socket.display()),
        ])
        .current_dir(&home)
        .env_clear()
        .env("HOME", &home)
        .env("CODEX_HOME", &codex)
        .env("PATH", std::env::var_os("PATH").unwrap_or_default())
        .env("SHELL", "/bin/sh")
        .stdin(std::process::Stdio::null())
        .stdout(std::process::Stdio::null())
        .kill_on_drop(true)
        .spawn()?;
    let mut term = signal(SignalKind::terminate())?;
    let mut hup = signal(SignalKind::hangup())?;
    for _ in 0..200 {
        if socket.exists() || child.try_wait()?.is_some() {
            break;
        }
        sleep(Duration::from_millis(50)).await;
    }
    ensure!(socket.exists(), "Isolated Codex did not start.");
    let host = Host::new(Config::load(home.clone(), true)?, Some(socket))?;
    let panel = Panel {
        inner: Default::default(),
        changed: watch::channel(()).0,
        disconnect: watch::channel(()).0,
        host: host.clone(),
        address: address.clone(),
    };
    let app = server::router(host.clone(), Some(panel.clone()));
    if tailscale {
        let ip = tailnet::address(false).await?;
        let ca = tailnet::Authority::load(&host.access, ip)?;
        let (port, _) = ca.serve(0, app.clone()).await?;
        panel.inner.lock().native = Some((format!("https://{ip}:{port}"), ca.pin));
    }
    let routes = Router::new()
        .route(
            "/mock",
            get(async || Html(include_str!("../../mock/index.html")))
                .post(control)
                .layer(DefaultBodyLimit::max(32000)),
        )
        .route("/mock/events", get(events))
        .route(
            "/v1/responses",
            post(
                async |State(panel): State<Panel>, Json(body): Json<Value>| {
                    model::response(panel, &body["input"])
                },
            )
            .layer(DefaultBodyLimit::max(32 * 1024 * 1024)),
        )
        .with_state(panel.clone())
        .fallback_service(app)
        .layer(middleware::from_fn_with_state(panel, local))
        .layer(middleware::from_fn(server::headers));
    println!("Mock model controls at http://{address}/mock");
    println!("Workspace: {} · Ctrl+C to remove", home.display());
    tokio::select! {
        status = child.wait() => bail!("Isolated Codex stopped: {}", status?),
        result = axum::serve(listener, routes) => result?,
        _ = tokio::signal::ctrl_c() => {},
        _ = term.recv() => {},
        _ = hup.recv() => {}
    }
    let _ = child.kill().await;
    Ok(())
}
