use super::Codex;
use anyhow::{Context, Result, anyhow, bail, ensure};
use bytes::Bytes;
use futures_util::{SinkExt, StreamExt};
use serde::{
    Deserialize,
    de::{DeserializeOwned, IgnoredAny},
};
use serde_json::{Value, json, value::RawValue};
use std::{
    collections::HashMap,
    env,
    path::PathBuf,
    sync::{Arc, Weak},
    time::Duration,
};
use tokio::{
    net::UnixStream,
    process::Command,
    sync::{mpsc, oneshot},
    time::timeout,
};
use tokio_tungstenite::{WebSocketStream, client_async, tungstenite::Message};

type Socket = WebSocketStream<UnixStream>;
type Reply = oneshot::Sender<Result<Bytes>>;
pub struct Call {
    message: Value,
    reply: Option<Reply>,
}
pub type Channel = mpsc::Sender<Call>;

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct Daemon {
    status: String,
    socket_path: Option<PathBuf>,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
pub(super) struct Page<T> {
    pub data: Vec<T>,
    pub next_cursor: Option<String>,
}

#[derive(Debug, Deserialize)]
pub struct Rejected {
    pub code: i64,
    pub message: String,
}
impl std::fmt::Display for Rejected {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        f.write_str(&self.message)
    }
}
impl std::error::Error for Rejected {}

#[derive(Deserialize, serde::Serialize)]
#[serde(untagged)]
pub enum Id {
    Number(i64),
    Text(String),
}

#[derive(Deserialize)]
struct Frame<'a> {
    id: Option<Id>,
    method: Option<String>,
    #[serde(borrow)]
    params: Option<&'a RawValue>,
    #[serde(borrow)]
    result: Option<&'a RawValue>,
    error: Option<Rejected>,
}

impl Frame<'_> {
    fn result(self, frame: &Bytes) -> Result<Bytes> {
        if let Some(error) = self.error {
            return Err(error.into());
        }
        Ok(match self.result {
            Some(result) => frame.slice_ref(result.get().as_bytes()),
            None => Bytes::from_static(b"null"),
        })
    }
}

impl Codex {
    async fn open(&self) -> Result<Socket> {
        let path = if let Some(path) = &self.socket {
            path.clone()
        } else if let Some(path) = env::var_os("AGENT_CODEX_SOCKET") {
            PathBuf::from(path)
        } else {
            let output = Command::new("codex")
                .args(["app-server", "daemon", "version"])
                .env("CODEX_HOME", &self.home)
                .kill_on_drop(true)
                .output()
                .await?;
            if !output.status.success() {
                let diagnostic = String::from_utf8_lossy(&output.stderr).to_ascii_lowercase();
                if ["oauth token", "not logged in", "unauthorized"]
                    .iter()
                    .any(|text| diagnostic.contains(text))
                {
                    bail!("Not logged in to Codex. Run codex login.");
                }
                bail!(
                    "Cannot check Codex. Start the Codex daemon with codex app-server daemon start."
                );
            }
            let data: Daemon = serde_json::from_slice(&output.stdout)?;
            ensure!(
                data.status == "running",
                "Start the Codex daemon with codex app-server daemon start."
            );
            data.socket_path.context("Missing daemon socket.")?
        };
        let (mut ws, _) = client_async("ws://localhost/", UnixStream::connect(path).await?).await?;
        let init = json!({
            "id":0, "method":"initialize",
            "params":{
                "clientInfo":{"name":"agent","title":"Agent","version":"1.0"},
                "capabilities":{
                    "experimentalApi":true,
                    "optOutNotificationMethods":["item/agentMessage/delta"]
                }
            }
        });
        ws.send(Message::text(init.to_string())).await?;
        while let Some(frame) = ws.next().await {
            let frame = frame?;
            if !frame.is_text() {
                continue;
            }
            let bytes = frame.into_data();
            let message: Frame = serde_json::from_slice(&bytes)?;
            if matches!(message.id, Some(Id::Number(0))) && message.method.is_none() {
                message.result(&bytes)?;
                ws.send(Message::text(r#"{"method":"initialized"}"#))
                    .await?;
                return Ok(ws);
            }
        }
        bail!("Codex disconnected.")
    }

    pub async fn execute(self: &Arc<Self>, method: &str, params: Value) -> Result<()> {
        self.request::<IgnoredAny>(method, params).await?;
        Ok(())
    }

    pub async fn request<T: DeserializeOwned>(
        self: &Arc<Self>,
        method: &str,
        params: Value,
    ) -> Result<T> {
        let tx = {
            let mut channel = self.channel.lock().await;
            if let Some(tx) = channel.as_ref().filter(|c| !c.is_closed()) {
                tx.clone()
            } else {
                let ws = timeout(Duration::from_secs(12), self.open())
                    .await
                    .context("Codex connection timed out.")??;
                let (tx, rx) = mpsc::channel(128);
                *channel = Some(tx.clone());
                tokio::spawn(Self::drive(Arc::downgrade(self), ws, rx, tx.downgrade()));
                tx
            }
        };
        let (reply, response) = oneshot::channel();
        let mut message = json!({"method":method});
        message["params"] = params;
        let call = Call {
            message,
            reply: Some(reply),
        };
        let result = timeout(Duration::from_secs(30), async {
            tx.send(call)
                .await
                .map_err(|_| anyhow!("Codex disconnected."))?;
            response.await.context("Codex disconnected.")?
        })
        .await
        .context("Codex did not respond. Refresh before retrying.")??;
        serde_json::from_slice(&result).with_context(|| format!("Invalid Codex reply to {method}"))
    }

    async fn drive(
        provider: Weak<Self>,
        mut ws: Socket,
        mut rx: mpsc::Receiver<Call>,
        sender: mpsc::WeakSender<Call>,
    ) {
        let mut next = 0i64;
        let mut pending = HashMap::<i64, Reply>::new();
        let mut idle = tokio::time::interval(Duration::from_secs(5));
        idle.reset();
        loop {
            tokio::select! {
                _ = idle.tick() => {
                    pending.retain(|_, reply| !reply.is_closed());
                    let Some(api) = provider.upgrade() else { break };
                    if !pending.is_empty() || api.voice.active() { continue }
                    let Ok(mut channel) = api.channel.try_lock() else { continue };
                    if rx.sender_strong_count() != 1 || !rx.is_empty() { continue }
                    if api.host.upgrade().is_some_and(|host| host.read(|store| {
                        store.has_clients() || store.threads.values().any(|t| {
                            t.managed() && t.session.key.split_once(':').is_some_and(|(name, _)| name == api.name)
                        })
                    })) { continue }
                    channel.take();
                    return
                }
                call = rx.recv() => {
                    let Some(mut call) = call else { break };
                    idle.reset();
                    if let Some(reply) = call.reply {
                        if reply.is_closed() { continue }
                        next += 1;
                        call.message["id"] = json!(next);
                        pending.retain(|_, r| !r.is_closed());
                        pending.insert(next, reply);
                    }
                    let send = ws.send(Message::text(call.message.to_string()));
                    if !matches!(timeout(Duration::from_secs(10), send).await, Ok(Ok(()))) {
                        break
                    }
                }
                frame = ws.next() => {
                    let Some(Ok(frame)) = frame else { break };
                    if frame.is_close() { break }
                    if !frame.is_text() && !frame.is_binary() { continue }
                    let bytes = frame.into_data();
                    let Ok(message) = serde_json::from_slice::<Frame>(&bytes) else { break };
                    if let Some(method) = message.method {
                        let (Some(api), Some(tx)) = (provider.upgrade(), sender.upgrade()) else {
                            break;
                        };
                        if method.starts_with("thread/realtime/") {
                            if let Some(params) = message.params {
                                api.voice.notify(&api, &method, params);
                            }
                            continue;
                        }
                        if let Some(params) = message.params
                            && let Ok(event) = serde_json::from_str(params.get()) {
                            api.generations.notify(&method, &event);
                            if let Some(host) = api.host.upgrade() {
                                api.event(&host, &method, event, message.id, tx);
                                continue;
                            }
                        }
                        if let Some(id) = message.id {
                            respond(tx, id, None);
                        }
                    } else if let Some(Id::Number(id)) = message.id && let Some(reply) = pending.remove(&id) {
                        let _ = reply.send(message.result(&bytes));
                    }
                }
            }
        }
        rx.close();
        let Some(api) = provider.upgrade() else {
            return;
        };
        api.voice.disconnect();
        if let Some(host) = api.host.upgrade() {
            host.disconnected(&api.name);
        }
    }
}

pub fn respond(tx: Channel, id: Id, answer: Option<oneshot::Receiver<bool>>) {
    tokio::spawn(async move {
        let message = if let Some(answer) = answer {
            let Ok(allow) = answer.await else { return };
            json!({"id":id,"result":{"decision":if allow{"accept"}else{"decline"}}})
        } else {
            json!({"id":id,"error":{"code":-32601,"message":"Unsupported request in Agent"}})
        };
        let _ = tx
            .send(Call {
                message,
                reply: None,
            })
            .await;
    });
}
