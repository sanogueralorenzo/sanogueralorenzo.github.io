mod target;
use crate::{
    CommandError, Engine, Exchange, GoalAction, Route, claude,
    codex::{goals, messages},
    sharing,
};
use anyhow::{Context, Result, ensure};
use goals::Goal;
use serde::Serialize;
use serde_json::Value;
use std::{collections::HashMap, path::Path, sync::Arc, time::Duration};
use target::Target;
use tokio::sync::watch;

pub enum Destination {
    New(Route),
    Session(String),
    Latest,
    Shortcut(Option<String>),
    Delegate,
}

pub struct SendMessage {
    pub destination: Destination,
    pub text: String,
    pub shared: Vec<sharing::Shared>,
    pub recovery_id: Option<String>,
}

#[derive(Clone, Serialize)]
#[serde(untagged)]
pub enum Delivery {
    Route {
        route: crate::config::Route,
    },
    Sent {
        id: String,
        session: Option<String>,
        goal: Option<Goal>,
    },
}

const RECEIPT_LIFETIME: Duration = Duration::from_secs(600);

type Receipt = std::result::Result<Delivery, CommandError>;
pub type Receipts = HashMap<String, watch::Receiver<Option<Receipt>>>;
pub(crate) struct Lock<'a>(&'a Engine, String);
impl Drop for Lock<'_> {
    fn drop(&mut self) {
        self.0.locks.lock().remove(&self.1);
        self.0.idle.notify_one();
    }
}

impl Engine {
    pub(crate) fn lock(&self, key: String) -> Result<Lock<'_>> {
        ensure!(
            self.locks.lock().insert(key.clone()),
            "Another change is in progress. Review and try again."
        );
        Ok(Lock(self, key))
    }

    pub async fn send(self: &Arc<Self>, request: String, message: SendMessage) -> Result<Delivery> {
        self.deliver(request, Some(message)).await
    }

    pub async fn receipt(self: &Arc<Self>, request: String) -> Result<Delivery> {
        self.deliver(request, None).await
    }

    async fn deliver(
        self: &Arc<Self>,
        request: String,
        message: Option<SendMessage>,
    ) -> Result<Delivery> {
        if !matches!(
            message.as_ref().map(|m| &m.destination),
            Some(Destination::Delegate | Destination::New(_))
        ) && self.store.lock().history.rows.is_empty()
        {
            self.recent().await;
        }
        ensure!(
            (16..=64).contains(&request.len())
                && request
                    .bytes()
                    .all(|b| b.is_ascii_alphanumeric() || b == b'-'),
            "Missing message ID."
        );
        let mut receipt = {
            let mut receipts = self.receipts.lock();
            if let Some(rx) = receipts.get(&request) {
                rx.clone()
            } else {
                if let Some(row) = self.store.lock().history.rows.get(&request) {
                    return Ok(Delivery::Sent {
                        id: request,
                        session: Some(row.key.clone()),
                        goal: None,
                    });
                }
                let message = message.context(CommandError::Unconfirmed)?;
                let (tx, rx) = watch::channel(None);
                receipts.insert(request.clone(), rx.clone());
                let host = self.clone();
                tokio::spawn(async move {
                    let result = host.submit(message, &request).await.map_err(|e| {
                        e.downcast::<CommandError>()
                            .unwrap_or_else(|e| CommandError::Other(e.to_string()))
                    });
                    tx.send_replace(Some(result));
                    let weak = Arc::downgrade(&host);
                    drop(tx);
                    drop(host);
                    tokio::time::sleep(RECEIPT_LIFETIME).await;
                    if let Some(engine) = weak.upgrade() {
                        engine.receipts.lock().remove(&request);
                    }
                });
                rx
            }
        };
        let result = receipt
            .wait_for(Option::is_some)
            .await
            .context("Delivery interrupted.")?
            .clone()
            .unwrap();
        result.map_err(Into::into)
    }

    async fn submit(self: &Arc<Self>, input: SendMessage, request: &str) -> Result<Delivery> {
        let text = input.text.trim();
        let (target, destination, text) = match &input.destination {
            Destination::New(route) => (Target::default(), Some(self.config.resolve(route)?), text),
            Destination::Shortcut(_) | Destination::Delegate
                if let Some((route, prompt)) = self.shortcut(text) =>
            {
                if prompt.is_empty() && input.shared.is_empty() {
                    return Ok(Delivery::Route { route });
                }
                (
                    Target::default(),
                    Some(self.config.resolve(&route)?),
                    prompt,
                )
            }
            Destination::Delegate => (Target::default(), Some(self.defaults()?), text),
            Destination::Session(key) | Destination::Shortcut(Some(key)) => {
                (self.conversation(Some(key), text)?, None, text)
            }
            Destination::Latest | Destination::Shortcut(None) => {
                (self.conversation(None, text)?, None, text)
            }
        };
        let goal = if let Some(id) = input.recovery_id {
            let key = target.key().to_owned();
            let _guard = self.lock(format!("queue:{key}"))?;
            let (text, params) = self.recover(&key, &id).await?;
            let goal = self
                .send_message(target, request, None, &text, Vec::new(), Some(params))
                .await?;
            self.discard(&key, &id)?;
            goal
        } else {
            let text = if text.is_empty() && !input.shared.is_empty() {
                if input.shared.len() == 1 {
                    "Review this attachment."
                } else {
                    "Review these attachments."
                }
            } else {
                text
            };
            self.send_message(target, request, destination, text, input.shared, None)
                .await?
        };
        let store = self.store.lock();
        Ok(Delivery::Sent {
            id: request.into(),
            session: store.history.rows.get(request).map(|row| row.key.clone()),
            goal,
        })
    }

    async fn send_message(
        self: &Arc<Self>,
        target: Target,
        request: &str,
        destination: Option<(&str, &Path)>,
        text: &str,
        shared: Vec<sharing::Shared>,
        recovery: Option<Value>,
    ) -> Result<Option<Goal>> {
        let key = target.key();
        let expected = target.expected_goal.as_ref();
        let fresh = target.session.is_none();
        let display = text.trim();
        ensure!(
            !display.is_empty() && display.encode_utf16().count() <= 32000,
            "Enter a message up to 32,000 characters."
        );
        let destination = match destination {
            None if fresh => Some(self.defaults()?),
            route => route,
        };
        let name = destination
            .map(|(name, _)| name)
            .or_else(|| key.split_once(':').map(|(name, _)| name))
            .context("Missing provider.")?;
        let provider = self
            .config
            .providers
            .get(name)
            .with_context(|| format!("Agent unavailable on host: {name}"))?;
        let api = self.codex.get(name);
        ensure!(
            shared.is_empty() || api.is_some(),
            "Sharing requires Codex."
        );
        let goal = if recovery.is_none()
            && let Some(api) = api
            && let Some(action) = goals::command(display, key)?
        {
            ensure!(
                shared.is_empty(),
                "Send the attachment separately from the goal."
            );
            if action == GoalAction::Show {
                let goal = api
                    .goal(key.split_once(':').context("Missing thread.")?.1)
                    .await?;
                ensure!(goal.is_some(), "No goal is set for this conversation.");
                return Ok(goal);
            }
            match action {
                GoalAction::Set(text) if !target.session.as_ref().is_some_and(|s| s.busy) => {
                    Some(text)
                }
                _ => {
                    self.change_goal(key, action, expected).await?;
                    return Ok(None);
                }
            }
        } else {
            None
        };
        let sharing::Attachments {
            prompt,
            names,
            images,
            uploads,
        } = sharing::attach(self, display, shared).await?;
        if let Some(pending) = &target.pending_request
            && goal.is_none()
        {
            self.wait_for_turn(key, pending).await?;
            let api = api.context("Queuing requires Codex.")?;
            let id = key.split_once(':').context("Missing thread.")?.1;
            let client = format!("agent-queue-{request}");
            let params = recovery
                .unwrap_or_else(|| messages::submission(id, client.clone(), &prompt, images));
            if !uploads.is_empty() {
                let mut store = self.store.lock();
                let thread = store.threads.get_mut(key).context("Session unavailable.")?;
                thread.queued_uploads.insert(client.clone(), uploads);
            }
            if let Err(error) = api.execute("thread/queue/add", params).await {
                if let Some(thread) = self.store.lock().threads.get_mut(key) {
                    thread.queued_uploads.remove(&client);
                }
                return Err(error);
            }
            return Ok(None);
        }
        let mut session = if let Some(s) = target.session {
            s
        } else {
            let (_, folder) = destination.context("Choose a project.")?;
            self.create_session(name, folder, crate::turn::title(display))
                .await?
        };
        let key = session.key.clone();
        let _guard = self.lock(key.clone())?;
        let id = key.split_once(':').context("Missing thread.")?.1;
        ensure!(!session.busy, "This request is already running.");
        if !fresh
            && let Some(api) = api
            && !api.voice.connected_to(id)
        {
            session.settings = api.resume(id).await?;
        }
        {
            let mut store = self.store.lock();
            ensure!(
                !store.threads.get(&key).is_some_and(|t| t.session.busy),
                "This request is already running."
            );
            let mut row = Exchange::new(request.into(), display.into());
            row.uploads = uploads.iter().map(|path| path.to_path_buf()).collect();
            row.files = names;
            store.history.track(row, &key, &session.cwd);
            let thread = store.threads.entry(key.clone()).or_default();

            thread.session = session;
            thread.begin(request, &prompt);
            thread.turn.as_mut().unwrap().uploads = uploads;
            store.changed(&key);
        }
        let result = if let Some(api) = api {
            if let Some(text) = goal {
                api.change_goal(id, GoalAction::Set(text), expected)
                    .await
                    .map(|v| self.update_goal(&key, v))
            } else {
                let params = recovery.unwrap_or_else(|| {
                    messages::submission(id, format!("agent-{request}:"), &prompt, images)
                });
                api.start_turn(params).await.map(|turn_id| {
                    self.started(&key, request, turn_id);
                })
            }
        } else {
            claude::send(self.clone(), &key, &provider.home, fresh, prompt, None).await
        };
        if let Err(error) = result {
            let mut store = self.store.lock();
            if let Some(t) = store.threads.get_mut(&key) {
                t.finish(&error.to_string(), false);
                store.changed(&key);
            }
            return Err(error);
        }
        if let (Some(api), Some((_, folder))) = (api, destination) {
            api.auto_title(id, folder, goal.unwrap_or(display));
        }
        Ok(None)
    }
    pub(crate) fn started(&self, key: &str, request: &str, turn_id: String) {
        let mut store = self.store.lock();
        if let Some(run) = store.threads.get_mut(key).and_then(|t| t.turn.as_mut())
            && run.busy
            && run.id == request
        {
            run.id = turn_id;
            run.interruptible = true;
            store.changed(key);
        }
    }
}
