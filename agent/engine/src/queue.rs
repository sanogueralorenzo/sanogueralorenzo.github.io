use crate::{
    Engine,
    codex::{Codex, Rejected},
};
use anyhow::{Context, Result, bail, ensure};
use serde::Serialize;
use serde_json::{Value, json};
use std::sync::Arc;

#[derive(Default)]
pub struct Queue {
    pub revision: u64,
    pub pending: bool,
    pub retry: bool,
}

impl Queue {
    pub fn invalidate(&mut self) {
        self.revision += 1;
        self.pending = false;
        self.retry = false;
    }
}

#[derive(Clone, Serialize)]
pub struct Recovery {
    pub id: String,
    pub text: String,
    #[serde(skip)]
    submission: Value,
    #[serde(skip)]
    queued_id: String,
}

pub enum QueueChange {
    Dismiss {
        recovery_id: String,
    },
    Update {
        queued_id: String,
        expected_text: String,
        action: QueueAction,
    },
}

pub enum QueueAction {
    Edit(String),
    Remove,
    Steer(String),
}

impl Engine {
    pub(crate) fn refresh_queue(self: &Arc<Self>, key: &str) {
        let Some((name, id)) = key.split_once(':') else {
            return;
        };
        let Some(api) = self.codex.get(name).cloned() else {
            return;
        };
        let revision = {
            let mut store = self.store.lock();
            let Some(t) = store.threads.get_mut(key) else {
                return;
            };
            if !t.watching() && !t.turn.as_ref().is_some_and(|r| r.stopped) {
                return;
            }
            t.queue.revision += 1;
            t.queue.pending = true;
            t.queue.revision
        };
        let host = self.clone();
        let (key, id) = (key.to_owned(), id.to_owned());
        tokio::spawn(async move {
            let _ = host.load_queue(&api, &key, &id, revision).await;
        });
    }

    pub(crate) async fn load_queue(
        &self,
        api: &Arc<Codex>,
        key: &str,
        id: &str,
        revision: u64,
    ) -> Result<()> {
        let queue = api.queue(id).await;
        let mut store = self.store.lock();
        let Some(t) = store
            .threads
            .get_mut(key)
            .filter(|t| t.queue.revision == revision)
        else {
            return Ok(());
        };
        let reconnecting = t.needs_sync();
        t.queue.pending = false;
        t.queue.retry = queue.is_err();
        let result = queue.map(|items| {
            if let Some(run) = &mut t.turn {
                run.set_queue(items);
            }
        });
        if reconnecting != t.needs_sync() {
            store.changed(key);
        } else {
            store.activity_changed(key);
        }
        result
    }

    pub(crate) fn discard(&self, key: &str, id: &str) -> Result<()> {
        let mut store = self.store.lock();
        let thread = store
            .threads
            .get_mut(key)
            .context("Request no longer available.")?;
        ensure!(
            thread.recovery.as_ref().is_some_and(|r| r.id == id),
            "This message was already handled."
        );
        thread.recovery = None;
        store.changed(key);
        Ok(())
    }

    pub(crate) async fn recover(&self, key: &str, recovery_id: &str) -> Result<(String, Value)> {
        let (name, id) = key.split_once(':').context("Missing thread.")?;
        let api = self
            .codex
            .get(name)
            .context("This message is unavailable.")?;
        let recovery = self
            .store
            .lock()
            .threads
            .get(key)
            .and_then(|t| t.recovery.as_ref())
            .filter(|r| r.id == recovery_id)
            .context("This message was already handled.")?
            .clone();
        let client_id = recovery.submission["clientUserMessageId"].as_str();
        ensure!(
            api.queued(id, &recovery.queued_id, client_id)
                .await?
                .is_none(),
            "This message is already queued."
        );
        Ok((recovery.text, recovery.submission))
    }

    async fn steer(&self, key: &str, turn: &str, mut params: Value, text: String) -> Result<()> {
        let api = self
            .codex
            .get(key.split(':').next().unwrap())
            .context("Steering requires Codex.")?;
        params["expectedTurnId"] = json!(turn);
        api.execute("turn/steer", params).await?;
        let mut store = self.store.lock();
        if let Some(run) = store.threads.get_mut(key).and_then(|t| t.turn.as_mut())
            && run.id == turn
            && !run.question.is_empty()
        {
            run.steers.push(text);
            store.changed(key);
        }
        Ok(())
    }

    pub async fn change_queue(&self, key: &str, cmd: QueueChange) -> Result<()> {
        let _guard = self.lock(format!("queue:{key}"))?;
        let (queued_id, expected_text, action) = match cmd {
            QueueChange::Dismiss { recovery_id } => {
                let pending = self.store.lock().threads.get(key).and_then(|thread| {
                    let recovery = thread.recovery.as_ref().filter(|r| r.id == recovery_id)?;
                    let client = recovery.submission["clientUserMessageId"].as_str()?;
                    thread
                        .queued_uploads
                        .contains_key(client)
                        .then(|| (recovery.queued_id.clone(), client.to_owned()))
                });
                if let Some((queued, client)) = pending {
                    let (name, id) = key.split_once(':').context("Missing thread.")?;
                    let api = self.codex.get(name).context("Provider unavailable.")?;
                    if api.queued(id, &queued, Some(&client)).await?.is_none()
                        && let Some(thread) = self.store.lock().threads.get_mut(key)
                    {
                        thread.queued_uploads.remove(&client);
                    }
                }
                return self.discard(key, &recovery_id);
            }
            QueueChange::Update {
                queued_id,
                expected_text,
                action,
            } => (queued_id, expected_text, action),
        };
        let (name, id) = key.split_once(':').context("Missing thread.")?;
        let api = self
            .codex
            .get(name)
            .context("This action is unavailable.")?;
        let item = api
            .queued(id, &queued_id, None)
            .await?
            .context("That message is no longer queued.")?;
        let entry = item.view();
        ensure!(
            entry.text == expected_text,
            "That queued message changed. Review it and try again."
        );
        {
            let store = self.store.lock();
            let thread = store
                .threads
                .get(key)
                .context("Request no longer available.")?;
            let run = thread
                .turn
                .as_ref()
                .context("Request no longer available.")?;
            if let QueueAction::Steer(turn) = &action {
                ensure!(
                    run.can_stop() && run.id == *turn,
                    "The turn changed or stopped."
                );
                ensure!(
                    thread.recovery.is_none(),
                    "Review the previous message before steering again."
                );
            } else {
                ensure!(
                    run.can_stop() || run.stopped,
                    "This action is no longer available."
                );
            }
        }
        let client = item.client_user_message_id.clone();
        let turn = match action {
            QueueAction::Edit(text) => {
                let text = text.trim();
                ensure!(
                    entry.editable && !text.is_empty() && text.encode_utf16().count() <= 32000,
                    "Cannot save this message."
                );
                return api.edit(id, item, text).await;
            }
            QueueAction::Remove => {
                ensure!(
                    api.delete(id, &queued_id).await?,
                    "That message is no longer queued."
                );
                if let Some(client) = client
                    && let Some(thread) = self.store.lock().threads.get_mut(key)
                {
                    thread.queued_uploads.remove(&client);
                }
                return Ok(());
            }
            QueueAction::Steer(turn) => turn,
        };
        let deleted = api.delete(id, &queued_id).await;
        let submission = item.params(id);
        match deleted {
            Ok(false) => bail!("That message is no longer queued."),
            Err(e) if e.is::<Rejected>() => return Err(e),
            Err(_) => {}
            Ok(true) => {
                match self
                    .steer(key, &turn, submission.clone(), entry.text.clone())
                    .await
                {
                    Ok(()) => {
                        if let Some(client) = client
                            && let Some(thread) = self.store.lock().threads.get_mut(key)
                        {
                            thread.accept_upload(&client);
                        }
                        return Ok(());
                    }
                    Err(e) if e.is::<Rejected>() => {
                        if api
                            .execute("thread/queue/add", submission.clone())
                            .await
                            .is_ok()
                        {
                            bail!("Could not steer. The message was returned to the queue.")
                        }
                    }
                    Err(_) => {}
                }
            }
        }
        let mut store = self.store.lock();
        if let Some(t) = store.threads.get_mut(key) {
            t.recovery = Some(Recovery {
                id: uuid::Uuid::new_v4().to_string(),
                text: entry.text,
                submission,
                queued_id: entry.id,
            });
            store.changed(key);
        }
        bail!("Delivery unconfirmed. Check the conversation before sending again.")
    }
}
