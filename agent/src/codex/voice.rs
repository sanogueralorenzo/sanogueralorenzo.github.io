use super::Codex;
use crate::Host;
use anyhow::{Context, Result, ensure};
use serde::Deserialize;
use serde_json::{json, value::RawValue};
use std::{fs::File, path::Path, sync::Arc, time::Duration};
use tokio::{sync::mpsc, task::JoinHandle, time::timeout};

#[derive(Clone)]
pub(super) enum Signal {
    Answer(String, String),
    Error(String, String),
    Closed(String),
    Disconnected,
}

pub struct Call {
    pub events: mpsc::Receiver<Result<String>>,
    pub task: JoinHandle<()>,
}

impl Codex {
    pub(super) fn voice_event(&self, method: &str, params: &RawValue) {
        #[derive(Deserialize)]
        #[serde(rename_all = "camelCase")]
        struct Event {
            thread_id: String,
            sdp: Option<String>,
            message: Option<String>,
        }
        if self.voice.receiver_count() == 0 {
            return;
        }
        let Ok(event) = serde_json::from_str::<Event>(params.get()) else {
            return;
        };
        let id = event.thread_id;
        let signal = match method {
            "thread/realtime/sdp" => Signal::Answer(id, event.sdp.unwrap_or_default()),
            "thread/realtime/error" => Signal::Error(id, event.message.unwrap_or_default()),
            "thread/realtime/closed" => Signal::Closed(id),
            _ => return,
        };
        let _ = self.voice.send(signal);
    }

    pub async fn call(
        self: &Arc<Self>,
        host: &Host,
        thread: Option<&str>,
        cwd: &Path,
        offer: String,
    ) -> Result<Call> {
        ensure!(
            offer.starts_with("v=0") && offer.len() <= 65536 && offer.contains("m=audio "),
            "Invalid voice offer."
        );
        let lock = File::create(host.access.0.join("voice.lock"))?;
        lock.try_lock()
            .context("End the current voice call first.")?;
        let account: serde_json::Value = self
            .request("account/read", json!({"refreshToken":false}))
            .await?;
        ensure!(
            account["account"]["type"] == "chatgpt",
            "Sign in to Codex with ChatGPT for voice."
        );
        let id = if let Some(id) = thread {
            self.resume(id).await?;
            id.to_owned()
        } else {
            self.start(cwd).await?
        };
        let api = self.clone();
        let (tx, events) = mpsc::channel(2);
        let task = tokio::spawn(async move {
            let _lock = lock;
            let mut signals = api.voice.subscribe();
            let request = json!({
                "threadId":id, "version":"v3", "outputModality":"audio",
                "includeStartupContext":true, "transport":{"type":"webrtc","sdp":offer}
            });
            if tx.is_closed() {
                return;
            }
            if let Err(error) = api.execute("thread/realtime/start", request).await {
                let _ = tx.send(Err(error)).await;
                return;
            }
            let mut connected = false;
            let deadline = tokio::time::sleep(Duration::from_secs(30));
            tokio::pin!(deadline);
            loop {
                tokio::select! {
                    _ = tx.closed() => break,
                    _ = &mut deadline, if !connected => {
                        let _ = tx.send(Err(anyhow::anyhow!("Voice connection timed out."))).await;
                        break;
                    }
                    event = signals.recv() => match event {
                        Ok(Signal::Answer(key,sdp)) if key == id && !connected => {
                            if tx.send(Ok(sdp)).await.is_err() { break; }
                            connected = true;
                        }
                        Ok(Signal::Error(key,message)) if key == id => {
                            let _ = tx.send(Err(anyhow::anyhow!("Voice failed: {message}"))).await;
                            break;
                        }
                        Ok(Signal::Closed(key)) if key == id => return,
                        Ok(Signal::Disconnected) | Err(_) => {
                            let _ = tx.send(Err(anyhow::anyhow!("Voice connection lost."))).await;
                            break;
                        }
                        _ => {}
                    }
                }
            }
            let _ = timeout(
                Duration::from_secs(3),
                api.execute("thread/realtime/stop", json!({"threadId":id})),
            )
            .await;
        });
        Ok(Call { events, task })
    }
}
