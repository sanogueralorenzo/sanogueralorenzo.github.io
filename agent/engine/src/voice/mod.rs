#[cfg(feature = "dictation")]
mod dictation;
mod transcript;

#[cfg(feature = "dictation")]
pub use dictation::Transcript;
pub(crate) use transcript::prompt;

use crate::{Engine, Route, Storage, Thread, codex::Codex, config::provider_home};
use anyhow::{Context, Result, anyhow, ensure};
use parking_lot::Mutex;
use serde::Deserialize;
use serde_json::{json, value::RawValue};
use std::{fs::File, path::Path, sync::Arc, time::Duration};
use tokio::{sync::mpsc, time::timeout};

#[derive(Default)]
pub(crate) struct Signals(Mutex<Option<Listener>>);

struct Listener {
    thread: String,
    title_folder: Option<std::path::PathBuf>,
    events: mpsc::Sender<Result<String>>,
}

impl Signals {
    pub(crate) fn connected_to(&self, id: &str) -> bool {
        self.0.lock().as_ref().is_some_and(|call| call.thread == id)
    }

    pub(crate) fn notify(&self, api: &Arc<Codex>, method: &str, params: &RawValue) {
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

    pub(crate) fn disconnect(&self) {
        if let Some(listener) = self.0.lock().take() {
            let _ = listener
                .events
                .try_send(Err(anyhow!("Voice connection lost.")));
        }
    }
}

pub async fn connecting<T>(setup: impl Future<Output = Result<T>>) -> Result<T> {
    timeout(Duration::from_secs(30), setup)
        .await
        .context("Voice connection timed out.")?
}

pub struct Call {
    api: Arc<Codex>,
    lock: Option<File>,
}

impl Call {
    pub fn local(home: &Path) -> Result<Self> {
        let api = Arc::new(Codex::new(
            "codex".into(),
            provider_home(home, "codex", false),
            None,
            Default::default(),
        ));
        Self::new(&api, &Storage::new(home)?)
    }

    pub async fn latest(&self, cwd: &Path) -> Result<Option<String>> {
        Ok(self
            .api
            .sessions(None, 20, None, Some(cwd), false)
            .await?
            .0
            .first()
            .and_then(|s| s.key.split_once(':'))
            .map(|(_, id)| id.to_owned()))
    }

    fn new(api: &Arc<Codex>, storage: &Storage) -> Result<Self> {
        let lock = File::open(&storage.dir)?;
        lock.try_lock()
            .context("End the current voice call first.")?;
        Ok(Self {
            api: api.clone(),
            lock: Some(lock),
        })
    }

    pub async fn connect(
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
        ensure!(
            api.chatgpt_account().await?,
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

    pub fn stop(&mut self) -> Option<tokio::task::JoinHandle<()>> {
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

pub struct Connection {
    pub call: Call,
    pub session: String,
    pub answer: String,
    pub events: mpsc::Receiver<Result<String>>,
    folder: Option<String>,
}

impl Engine {
    pub async fn call(&self, key: &str, route: Option<Route>, offer: String) -> Result<Connection> {
        let (provider, folder, thread) = if key.is_empty() {
            let (provider, folder) = match route {
                Some(route) => self.config.resolve(&route)?,
                None => self.defaults()?,
            };
            (provider, folder, None)
        } else {
            let (provider, id) = key.split_once(':').context("Select a Codex chat.")?;
            let store = self.store.lock();
            let chat = store.threads.get(key).context("Select the chat again.")?;
            ensure!(
                !chat.session.busy,
                "Wait for the current turn to finish before calling."
            );
            (provider, self.config.home.as_path(), Some(id))
        };
        let api = self
            .codex
            .get(provider)
            .context("Live voice requires a Codex chat.")?;
        let mut call = Call::new(api, &self.storage)?;
        let (id, answer, events) = connecting(call.connect(thread, folder, offer)).await?;

        Ok(Connection {
            call,
            session: format!("{provider}:{id}"),
            answer,
            events,
            folder: thread
                .is_none()
                .then(|| folder.to_string_lossy().into_owned()),
        })
    }

    pub fn register_call(&self, connection: &Connection) {
        if let Some(folder) = &connection.folder {
            let mut chat = Thread::default();
            chat.session.key = connection.session.clone();
            chat.session.cwd = folder.clone();
            self.store
                .lock()
                .threads
                .entry(connection.session.clone())
                .or_insert(chat);
        }
    }
}
