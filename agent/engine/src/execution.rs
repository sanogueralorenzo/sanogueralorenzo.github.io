mod error;
pub use error::ExecutionError;

use crate::{
    Command, Config, Control, Engine, Route, Session, Storage, claude, codex::messages, turn::title,
};
use anyhow::{Context, Result, bail, ensure};
use serde::Serialize;
use serde_json::json;
use std::{
    path::{Path, PathBuf},
    sync::Arc,
    time::Duration,
};
use tokio::{sync::watch, time::timeout};
use uuid::Uuid;

pub fn session_url(provider: &str, id: &str) -> String {
    if provider.starts_with("codex") {
        format!("codex://threads/{id}")
    } else {
        format!("claude://resume?session={id}")
    }
}

pub struct Executor {
    engine: Arc<Engine>,
}

pub struct Execution<'a> {
    pub command: &'a str,
    pub cwd: &'a Path,
    pub session: Option<&'a str>,
    pub title: Option<&'a str>,
    pub prompt: String,
}

#[derive(Serialize)]
pub struct Activity {
    pub session: String,
    title: String,
    cwd: String,
    pub progress: Option<String>,
    pub approval: Option<Decision>,
    turn: Option<String>,
}

#[derive(Serialize)]
pub struct Decision {
    pub id: String,
    pub text: String,
}

impl Engine {
    pub(crate) async fn create_session(
        &self,
        name: &str,
        folder: &Path,
        title: String,
    ) -> Result<Session> {
        ensure!(folder.is_dir(), "Folder unavailable. Check config.json");
        let (id, settings) = if let Some(api) = self.codex.get(name) {
            api.start(folder).await?
        } else {
            (Uuid::new_v4().to_string(), Default::default())
        };
        Ok(Session {
            key: format!("{name}:{id}"),
            settings,
            title,
            cwd: folder.to_string_lossy().into_owned(),
            ..Default::default()
        })
    }
}

impl Executor {
    pub fn new(
        dir: PathBuf,
        commands: impl IntoIterator<Item = (String, Command)>,
    ) -> Result<Self> {
        let home = std::env::home_dir().context("Missing home directory.")?;
        let config = Config::from_commands(home, commands, false)?;
        Ok(Self {
            engine: Engine::build(Storage { dir }, config, None, None),
        })
    }

    pub fn configured(home: PathBuf) -> Result<Self> {
        Ok(Self {
            engine: Engine::new(home, None)?,
        })
    }

    pub fn task(&self, text: &str) -> Result<(Route, Execution<'_>)> {
        let text = text.trim();
        let (route, prompt) = match self.engine.shortcut(text) {
            Some(destination) => destination,
            None => (
                self.engine
                    .read(|s| s.defaults.clone())
                    .context("Missing defaults.")?,
                text,
            ),
        };
        ensure!(
            !prompt.is_empty(),
            "Include a task after the command and project."
        );
        ensure!(
            prompt.encode_utf16().count() <= 32000,
            "Task exceeds 32,000 characters."
        );
        let (provider, cwd) = self.engine.config.resolve(&route)?;
        let command = self.engine.config.command_for(provider)?;
        Ok((
            route,
            Execution {
                command,
                cwd,
                session: None,
                title: None,
                prompt: prompt.into(),
            },
        ))
    }

    pub fn changes(&self) -> watch::Receiver<()> {
        self.engine.changes()
    }

    pub fn active(&self) -> Vec<Activity> {
        self.engine.read(|store| {
            store
                .threads
                .values()
                .filter_map(|thread| {
                    let run = thread.turn.as_ref().filter(|run| run.busy)?;
                    Some(Activity {
                        session: thread.session.key.clone(),
                        title: thread.session.title.clone(),
                        cwd: thread.session.cwd.clone(),
                        progress: run.progress.last().map(|s| s.chars().take(500).collect()),
                        approval: run.approvals.front().map(|a| Decision {
                            id: a.id.clone(),
                            text: a.text.clone(),
                        }),
                        turn: run.can_stop().then(|| run.id.clone()),
                    })
                })
                .collect()
        })
    }

    pub async fn control(&self, key: &str, action: Control) -> Result<()> {
        self.engine.control(key, action).await
    }

    pub async fn execute(
        &self,
        input: Execution<'_>,
        cancel: watch::Receiver<bool>,
        checkpoint: impl FnOnce(&str),
    ) -> Result<(String, String), ExecutionError> {
        self.run(input, cancel, checkpoint)
            .await
            .map_err(Into::into)
    }

    async fn run(
        &self,
        input: Execution<'_>,
        mut cancel: watch::Receiver<bool>,
        checkpoint: impl FnOnce(&str),
    ) -> Result<(String, String)> {
        let engine = &self.engine;
        let name = engine.config.provider(input.command)?;
        let provider = &engine.config.providers[name];
        let api = engine.codex.get(name);
        ensure!(
            input.cwd.is_absolute() && input.cwd.is_dir(),
            "Workspace missing."
        );
        ensure!(!*cancel.borrow(), "Cancelled");
        let name_hint = input.title.map(title).filter(|name| !name.is_empty());
        let title = name_hint.clone().unwrap_or_else(|| title(&input.prompt));
        let session = match input.session {
            Some(id) => Session {
                key: format!("{name}:{id}"),
                cwd: input.cwd.to_string_lossy().into_owned(),
                title,
                ..Default::default()
            },
            None => engine.create_session(name, input.cwd, title).await?,
        };
        let key = session.key.clone();
        let _lock = engine.lock(key.clone())?;
        let id = key.split_once(':').context("Invalid session")?.1;
        ensure!(
            Uuid::parse_str(id).is_ok_and(|v| v.to_string() == id),
            "Invalid session"
        );
        let fresh = input.session.is_none();
        if let Some(api) = api {
            if fresh {
                checkpoint(id);
                if let Some(name) = name_hint.as_deref() {
                    let _ = api
                        .execute("thread/name/set", json!({"threadId":id,"name":name}))
                        .await;
                }
            } else {
                api.resume(id).await?;
            }
        }
        ensure!(!*cancel.borrow(), "Cancelled");
        let request = Uuid::new_v4().to_string();
        let mut changes = engine.changes();
        {
            let mut store = engine.store.lock();
            let thread = store.threads.entry(key.clone()).or_default();
            thread.session = session;
            thread.begin(&request, &input.prompt);
        }
        let _active = Active { engine, key: &key };
        if let Some(api) = api {
            let params =
                messages::submission(id, format!("agent-{request}:"), &input.prompt, Vec::new());
            let turn = api.start_turn(params).await?;
            engine.started(&key, &request, turn);
        } else {
            claude::send(
                engine.clone(),
                &key,
                &provider.home,
                fresh,
                input.prompt,
                name_hint.as_deref(),
            )
            .await?;
        }
        let finish = self.finish(&key, &mut changes);
        tokio::pin!(finish);
        tokio::select! {
            result = &mut finish => Ok((id.to_owned(), result?)),
            _ = async { let _ = cancel.wait_for(|v| *v).await; } => {
                if self.interrupt(&key).await {
                    let _ = timeout(Duration::from_secs(5), finish).await;
                }
                bail!("Cancelled")
            }
        }
    }

    async fn interrupt(&self, key: &str) -> bool {
        let turn = self.engine.read(|store| {
            let turn = store.thread(key)?.turn.as_ref()?;
            turn.can_stop().then(|| turn.id.clone())
        });
        let Some(turn) = turn else { return false };
        matches!(
            timeout(
                Duration::from_secs(3),
                self.control(key, Control::Stop { turn })
            )
            .await,
            Ok(Ok(()))
        )
    }

    async fn finish(&self, key: &str, changes: &mut watch::Receiver<()>) -> Result<String> {
        loop {
            changes.borrow_and_update();
            {
                let mut store = self.engine.store.lock();
                let thread = store.threads.get_mut(key).context("Session lost")?;
                ensure!(!thread.disconnected, "Codex disconnected");
                let run = thread.turn.as_mut().context("Turn lost")?;
                if !run.busy {
                    ensure!(!run.stopped, "Cancelled");
                    if !run.error.is_empty() {
                        bail!("{}", run.error);
                    }
                    return Ok(std::mem::take(&mut run.answer));
                }
            }
            changes.changed().await?;
        }
    }
}

struct Active<'a> {
    engine: &'a Engine,
    key: &'a str,
}

impl Drop for Active<'_> {
    fn drop(&mut self) {
        self.engine.store.lock().threads.remove(self.key);
    }
}
