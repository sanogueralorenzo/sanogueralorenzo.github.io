mod cli;
mod dictation;
mod transcript;
mod web;

pub use cli::cli;
pub use dictation::transcribe;
pub use transcript::prompt;
pub use web::web;

use crate::{Access, codex::Codex};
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
    title_folder: Option<std::path::PathBuf>,
    events: mpsc::Sender<Result<String>>,
}

impl Signals {
    pub fn connected_to(&self, id: &str) -> bool {
        self.0.lock().as_ref().is_some_and(|call| call.thread == id)
    }

    pub fn notify(&self, api: &Arc<Codex>, method: &str, params: &RawValue) {
        #[derive(Deserialize)]
        #[serde(rename_all = "camelCase")]
        struct Event<'a> {
            thread_id: &'a str,
            sdp: Option<String>,
            message: Option<String>,
            role: Option<String>,
            text: Option<String>,
        }
        if !matches!(
            method,
            "thread/realtime/transcript/done"
                | "thread/realtime/sdp"
                | "thread/realtime/error"
                | "thread/realtime/closed"
        ) {
            return;
        }
        let mut active = self.0.lock();
        let Some(listener) = active.as_mut() else {
            return;
        };
        if method == "thread/realtime/transcript/done" && listener.title_folder.is_none() {
            return;
        }
        let Ok(event) = serde_json::from_str::<Event>(params.get()) else {
            return;
        };
        if listener.thread != event.thread_id {
            return;
        }
        if method == "thread/realtime/transcript/done" {
            if event.role.as_deref() == Some("user")
                && let Some(text) = event.text.filter(|t| !t.trim().is_empty())
                && let Some(folder) = listener.title_folder.take()
            {
                api.auto_title(&listener.thread, &folder, &text);
            }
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

async fn connecting<T>(setup: impl Future<Output = Result<T>>) -> Result<T> {
    timeout(Duration::from_secs(30), setup)
        .await
        .context("Voice connection timed out.")?
}

struct Call {
    api: Arc<Codex>,
    lock: Option<File>,
}

impl Call {
    fn new(api: &Arc<Codex>, access: &Access) -> Result<Self> {
        let lock = File::open(&access.0)?;
        lock.try_lock()
            .context("End the current voice call first.")?;
        Ok(Self {
            api: api.clone(),
            lock: Some(lock),
        })
    }

    async fn connect(
        &mut self,
        thread: Option<&str>,
        cwd: &Path,
        offer: String,
    ) -> Result<(String, String, mpsc::Receiver<Result<String>>)> {
        ensure!(
            offer.starts_with("v=0") && offer.len() <= 65536 && offer.contains("m=audio "),
            "Invalid voice offer."
        );
        let api = &self.api;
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
            api.start(cwd).await?.0
        };
        let (tx, mut events) = mpsc::channel(2);
        let request = json!({
            "threadId":id, "version":"v3", "outputModality":"audio",
            "includeStartupContext":true, "transport":{"type":"webrtc","sdp":offer}
        });
        *api.voice.0.lock() = Some(Listener {
            thread: id.clone(),
            title_folder: thread.is_none().then(|| cwd.to_owned()),
            events: tx,
        });
        if let Err(error) = api.execute("thread/realtime/start", request).await {
            api.voice.0.lock().take();
            return Err(error);
        }
        let answer = events
            .recv()
            .await
            .context("Voice ended before connecting.")??;
        Ok((id, answer, events))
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
