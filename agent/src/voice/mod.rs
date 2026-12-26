mod cli;
mod dictation;
mod web;

pub use cli::cli;
pub use dictation::transcribe;
pub use web::web;

use crate::{Host, codex::Codex};
use anyhow::{Context, Result, anyhow, ensure};
use parking_lot::Mutex;
use serde::Deserialize;
use serde_json::{json, value::RawValue};
use std::{fs::File, path::Path, sync::Arc, time::Duration};
use tokio::{sync::mpsc, time::timeout};

#[derive(Default)]
pub struct Signals(Mutex<Option<Listener>>);

struct Listener {
    thread: String,
    events: mpsc::Sender<Result<String>>,
}

impl Signals {
    pub fn notify(&self, method: &str, params: &RawValue) {
        #[derive(Deserialize)]
        #[serde(rename_all = "camelCase")]
        struct Event<'a> {
            thread_id: &'a str,
            sdp: Option<String>,
            message: Option<String>,
        }
        if !matches!(
            method,
            "thread/realtime/sdp" | "thread/realtime/error" | "thread/realtime/closed"
        ) {
            return;
        }
        let mut active = self.0.lock();
        let Some(listener) = active.as_ref() else {
            return;
        };
        let Ok(event) = serde_json::from_str::<Event>(params.get()) else {
            return;
        };
        if listener.thread != event.thread_id {
            return;
        }
        if method == "thread/realtime/closed" {
            active.take();
            return;
        }
        let result = match event.sdp {
            Some(sdp) => Ok(sdp),
            None => Err(anyhow!(
                "{}",
                event
                    .message
                    .as_deref()
                    .unwrap_or("Voice connection failed.")
            )),
        };
        let _ = listener.events.try_send(result);
    }

    pub fn disconnect(&self) {
        if let Some(listener) = self.0.lock().take() {
            let _ = listener
                .events
                .try_send(Err(anyhow!("Voice connection lost.")));
        }
    }
}

struct Call {
    api: Arc<Codex>,
    events: mpsc::Receiver<Result<String>>,
    lock: Option<File>,
}

impl Call {
    async fn start(
        api: &Arc<Codex>,
        host: &Host,
        thread: Option<&str>,
        cwd: &Path,
        offer: String,
    ) -> Result<Self> {
        ensure!(
            offer.starts_with("v=0") && offer.len() <= 65536 && offer.contains("m=audio "),
            "Invalid voice offer."
        );
        let lock = File::open(&host.access.0)?;
        lock.try_lock()
            .context("End the current voice call first.")?;
        let account: serde_json::Value = api
            .request("account/read", json!({"refreshToken":false}))
            .await?;
        ensure!(
            account["account"]["type"] == "chatgpt",
            "Sign in to Codex with ChatGPT for voice."
        );
        let id = if let Some(id) = thread {
            api.resume(id).await?;
            id.to_owned()
        } else {
            api.start(cwd).await?
        };
        let (tx, events) = mpsc::channel(2);
        let call = Self {
            api: api.clone(),
            events,
            lock: Some(lock),
        };
        let request = json!({
            "threadId":id, "version":"v3", "outputModality":"audio",
            "includeStartupContext":true, "transport":{"type":"webrtc","sdp":offer}
        });
        *api.voice.0.lock() = Some(Listener {
            thread: id,
            events: tx,
        });
        if let Err(error) = api.execute("thread/realtime/start", request).await {
            api.voice.0.lock().take();
            return Err(error);
        }
        Ok(call)
    }

    async fn answer(&mut self) -> Result<String> {
        timeout(Duration::from_secs(30), self.events.recv())
            .await
            .context("Voice connection timed out.")?
            .context("Voice ended before connecting.")?
    }

    fn stop(&mut self) -> Option<tokio::task::JoinHandle<()>> {
        let lock = self.lock.take()?;
        let listener = self.api.voice.0.lock().take()?;
        let api = self.api.clone();
        Some(tokio::spawn(async move {
            let _lock = lock;
            let _ = timeout(
                Duration::from_secs(3),
                api.execute("thread/realtime/stop", json!({"threadId":listener.thread})),
            )
            .await;
        }))
    }
}

impl Drop for Call {
    fn drop(&mut self) {
        self.stop();
    }
}
