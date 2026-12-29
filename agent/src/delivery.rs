use crate::feed::Row;
use crate::server::{Action, Input};
use crate::{
    Host, claude,
    codex::{goals, messages},
    sharing,
    turn::Session,
};
use anyhow::{Context, Result, anyhow, ensure};
use goals::Goal;
use serde::Serialize;
use serde_json::Value;
use std::{
    collections::HashMap,
    path::Path,
    sync::Arc,
    time::{Duration, Instant},
};
use tokio::sync::watch;
use uuid::Uuid;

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

type Receipt = std::result::Result<Delivery, String>;
pub type Receipts = HashMap<String, (Instant, watch::Receiver<Option<Receipt>>)>;
pub(crate) struct Lock<'a>(&'a Host, String);
impl Drop for Lock<'_> {
    fn drop(&mut self) {
        self.0.locks.lock().remove(&self.1);
    }
}

impl Host {
    pub(crate) fn lock(&self, key: String) -> Result<Lock<'_>> {
        ensure!(
            self.locks.lock().insert(key.clone()),
            "Another change is in progress. Review and try again."
        );
        Ok(Lock(self, key))
    }
    pub async fn deliver(self: &Arc<Self>, mut input: Input) -> Result<Delivery> {
        if self.store.lock().feed.rows.is_empty() {
            self.recent().await;
        }
        let request = input.request.take().context("Missing message ID.")?;
        ensure!(
            (16..=64).contains(&request.len())
                && request
                    .bytes()
                    .all(|b| b.is_ascii_alphanumeric() || b == b'-'),
            "Missing message ID."
        );
        let mut receipt = {
            let mut receipts = self.receipts.lock();
            receipts.retain(|_, (time, _)| time.elapsed() < Duration::from_secs(600));
            if let Some((_, rx)) = receipts.get(&request) {
                rx.clone()
            } else {
                if let Some(row) = self.store.lock().feed.rows.get(&request) {
                    return Ok(Delivery::Sent {
                        id: request,
                        session: Some(row.key.clone()),
                        goal: None,
                    });
                }
                ensure!(
                    input.action != Action::Receipt,
                    "Delivery unconfirmed. Your draft is still here."
                );
                let (tx, rx) = watch::channel(None);
                receipts.insert(request.clone(), (Instant::now(), rx.clone()));
                let host = self.clone();
                let request = request.clone();
                tokio::spawn(async move {
                    let result = host.send(input, &request).await.map_err(|e| e.to_string());
                    tx.send_replace(Some(result));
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
        result.map_err(|e| anyhow!(e))
    }

    async fn send(self: &Arc<Self>, mut input: Input, request: &str) -> Result<Delivery> {
        let mut destination = None;
        if input.action == Action::Send {
            if input.route.is_none()
                && let Some((route, prompt)) = self.config.shortcut(&input.text)
            {
                if prompt.is_empty() && input.shared.is_none() {
                    return Ok(Delivery::Route { route });
                }
                input.route = Some(route);
                input.text = prompt.into();
            }
            if let Some(route) = &input.route {
                destination = Some(self.config.resolve(route)?);
                input.key.clear();
            } else {
                self.conversation(&mut input)?;
            }
            if input.text.trim().is_empty() && input.shared.is_some() {
                input.text = "Review this attachment.".into();
            }
        }
        let goal = if let Some(id) = input.recovery_id.take() {
            let key = input.key.clone();
            let _guard = self.lock(format!("queue:{key}"))?;
            let (text, params) = self.recover(&key, &id).await?;
            input.text = text;
            input.shared = None;
            let goal = self
                .send_message(input, request, None, Some(params))
                .await?;
            self.discard(&key, &id)?;
            goal
        } else {
            self.send_message(input, request, destination, None).await?
        };
        let store = self.store.lock();
        let session = store.feed.rows.get(request).map(|row| &row.key);
        Ok(Delivery::Sent {
            id: request.into(),
            session: session.cloned(),
            goal,
        })
    }

    async fn wait_for_turn(&self, key: &str, request: &str) -> Result<()> {
        let deadline = tokio::time::Instant::now() + Duration::from_secs(30);
        loop {
            let mut changes = {
                let store = self.store.lock();
                let thread = store
                    .threads
                    .get(key)
                    .context("Conversation unavailable.")?;
                ensure!(!thread.needs_sync(), "Reconnecting. Try again shortly.");
                let turn = thread.turn.as_ref().context("Request unavailable.")?;
                ensure!(
                    store.feed.latest.get(key).is_some_and(|id| id == request)
                        && turn.local
                        && !turn.stopped
                        && turn.error.is_empty(),
                    "The turn changed or stopped. Review your draft before sending."
                );
                if !turn.busy || turn.can_stop() {
                    return Ok(());
                }
                store.subscribe()
            };
            tokio::time::timeout_at(deadline, changes.changed())
                .await
                .context("This turn is still starting. Your draft is saved.")??;
        }
    }

    async fn send_message(
        self: &Arc<Self>,
        input: Input,
        request: &str,
        destination: Option<(&str, &Path)>,
        recovery: Option<Value>,
    ) -> Result<Option<Goal>> {
        let key = input.key.as_str();
        let shared = input.shared;
        let expected = input.expected_goal.as_ref();
        let fresh = key.is_empty();
        let queue = input.follow_up_to.is_some() || input.action == Action::Queue;
        ensure!(!queue || !fresh, "Reply to an active request.");
        let display = input.text.trim();
        ensure!(
            !display.is_empty() && display.encode_utf16().count() <= 32000,
            "Enter a message up to 32,000 characters."
        );
        let (name, folder) = destination.unwrap_or_else(|| self.config.destination(key));
        let provider = self
            .config
            .providers
            .get(name)
            .with_context(|| format!("Agent unavailable on host: {name}"))?;
        let api = self.codex.get(name);
        let current = self
            .store
            .lock()
            .threads
            .get(key)
            .map(|t| t.session.clone());
        ensure!(
            fresh || current.is_some(),
            "The original request is unavailable. Describe the work again."
        );
        ensure!(shared.is_none() || api.is_some(), "Sharing requires Codex.");
        let goal = if recovery.is_none()
            && let Some(api) = api
            && let Some((action, text)) = goals::command(display, key)?
        {
            ensure!(
                shared.is_none(),
                "Send the attachment separately from the goal."
            );
            if action == Action::ShowGoal {
                let goal = api
                    .goal(key.split_once(':').context("Missing thread.")?.1)
                    .await?;
                ensure!(goal.is_some(), "No goal is set for this conversation.");
                return Ok(goal);
            }
            if action != Action::SetGoal || current.as_ref().is_some_and(|s| s.busy) {
                self.change_goal(key, action, text, expected).await?;
                return Ok(None);
            }
            Some(text)
        } else {
            None
        };
        let file = shared.as_ref().map(|s| s.name.clone()).unwrap_or_default();
        let (prompt, image) = sharing::attach(&self.access.0, display, shared).await?;
        if queue && goal.is_none() {
            if let Some(parent) = &input.follow_up_to {
                self.wait_for_turn(key, parent).await?;
            } else {
                let allowed = self
                    .store
                    .lock()
                    .threads
                    .get(key)
                    .and_then(|t| t.turn.as_ref())
                    .is_some_and(|r| r.can_stop() && input.turn.as_deref() == Some(&r.id));
                ensure!(
                    allowed,
                    "That turn ended. Review your draft before sending a new message."
                );
            }
            let api = api.context("Queuing requires Codex.")?;
            let id = key.split_once(':').context("Missing thread.")?.1;
            let params = recovery.unwrap_or_else(|| {
                messages::submission(id, format!("agent-queue-{request}"), &prompt, image)
            });
            api.execute("thread/queue/add", params).await?;
            return Ok(None);
        }
        let mut session = if let Some(s) = current {
            s
        } else {
            ensure!(folder.is_dir(), "Folder unavailable. Check config.json");
            let (id, settings) = if let Some(api) = api {
                api.start(folder).await?
            } else {
                (Uuid::new_v4().to_string(), Default::default())
            };
            Session {
                key: format!("{name}:{id}"),
                settings,
                title: crate::turn::title(display),
                cwd: folder.to_string_lossy().into_owned(),
                ..Default::default()
            }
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
            let mut row = Row::new(request.into(), display.into());
            if !file.is_empty()
                && let Some((_, path)) = prompt.rsplit_once("\nShared file: ")
            {
                row.upload = path.into();
            }
            row.file = file;
            store.feed.track(row, &key, &session.cwd);
            let thread = store.threads.entry(key.clone()).or_default();

            thread.session = session;
            thread.begin(request, &prompt);
            store.changed(&key);
        }
        let result = if let Some(api) = api {
            if let Some(text) = goal {
                api.change_goal(id, Action::SetGoal, text, expected)
                    .await
                    .map(|v| self.update_goal(&key, v))
            } else {
                let params = recovery.unwrap_or_else(|| {
                    messages::submission(id, format!("agent-{request}:"), &prompt, image)
                });
                api.start_turn(params).await.map(|turn_id| {
                    let mut store = self.store.lock();
                    if let Some(run) = store.threads.get_mut(&key).and_then(|t| t.turn.as_mut())
                        && run.busy
                        && run.id == request
                    {
                        run.id = turn_id;
                        run.interruptible = true;
                        store.changed(&key);
                    }
                })
            }
        } else {
            claude::send(self.clone(), &key, &provider.home, fresh, prompt).await
        };
        if let Err(error) = result {
            let mut store = self.store.lock();
            if let Some(t) = store.threads.get_mut(&key) {
                t.finish(&error.to_string(), false);
                store.changed(&key);
            }
            return Err(error);
        }
        if fresh && let Some(api) = api {
            api.auto_title(id, folder, goal.unwrap_or(display));
        }
        Ok(None)
    }
}
