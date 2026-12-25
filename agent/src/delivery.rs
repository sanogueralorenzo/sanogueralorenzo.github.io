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
use serde_json::{Value, json};
use std::{
    collections::HashMap,
    sync::Arc,
    time::{Duration, Instant},
};
use tokio::sync::watch;
use uuid::Uuid;

type Receipt = std::result::Result<(String, Option<Goal>), String>;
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
    pub async fn deliver(self: &Arc<Self>, mut input: Input) -> Result<Value> {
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
                if self.store.lock().feed.rows.contains_key(&request) {
                    return Ok(json!({"id":request}));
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
        let (_, goal) = result.map_err(|e| anyhow!(e))?;
        Ok(json!({"id":request,"goal":goal}))
    }

    async fn send(
        self: &Arc<Self>,
        mut input: Input,
        request: &str,
    ) -> Result<(String, Option<Goal>)> {
        if input.action == Action::Send {
            self.conversation(&mut input).await?;
        }
        let Some(id) = input.recovery_id.take() else {
            return self.send_message(input, request, None).await;
        };
        let key = input.key.clone();
        let _guard = self.lock(format!("queue:{key}"))?;
        let (text, params) = self.recover(&key, &id).await?;
        input.text = text;
        input.shared = None;
        let result = self.send_message(input, request, Some(params)).await?;
        self.discard(&key, &id)?;
        Ok(result)
    }

    async fn send_message(
        self: &Arc<Self>,
        input: Input,
        request: &str,
        recovery: Option<Value>,
    ) -> Result<(String, Option<Goal>)> {
        let key = input.key.as_str();
        let shared = input.shared;
        let expected = input.expected_goal.as_ref();
        let fresh = key.is_empty();
        let queue = matches!(input.action, Action::Queue | Action::Redirect);
        ensure!(!queue || !fresh, "Reply to an active request.");
        let (name, folder, question) = self.config.destination(key, &input.text)?;
        let provider = self
            .config
            .providers
            .get(&name)
            .with_context(|| format!("Agent unavailable on host: {name}"))?;
        let api = self.codex.get(&name);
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
        let goal = if input.action != Action::Redirect
            && recovery.is_none()
            && let Some(api) = api
            && let Some((action, text)) = goals::command(question, key)?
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
                return Ok((key.into(), goal));
            }
            if action != Action::SetGoal || current.as_ref().is_some_and(|s| s.busy) {
                self.change_goal(key, action, text, expected).await?;
                return Ok((key.into(), None));
            }
            Some(text)
        } else {
            None
        };
        let display = input.text.clone();
        let prefix = display
            .strip_suffix(question)
            .unwrap_or_default()
            .to_owned();
        let question = if input.quote.is_empty() {
            question.to_owned()
        } else {
            format!("Quoted passage:\n{}\n\n{}", input.quote, question)
        };
        let file = shared.as_ref().map(|s| s.name.clone()).unwrap_or_default();
        let (prompt, image) = sharing::attach(&self.access.0, &question, shared).await?;
        if queue && goal.is_none() {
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
            let api = api.context("Queuing requires Codex.")?;
            let id = key.split_once(':').context("Missing thread.")?.1;
            let params = recovery.unwrap_or_else(|| {
                messages::submission(id, format!("agent-queue-{request}"), &prompt, image)
            });
            if input.action == Action::Redirect {
                self.steer(key, input.turn.as_deref(), params, display)
                    .await?;
            } else {
                api.execute("thread/queue/add", params).await?;
            }
            return Ok((key.into(), None));
        }
        let session = if let Some(s) = current {
            s
        } else {
            ensure!(folder.is_dir(), "Folder unavailable. Check config.json");
            let id = if let Some(api) = api {
                api.start(folder).await?
            } else {
                Uuid::new_v4().to_string()
            };
            Session {
                key: format!("{name}:{id}"),
                title: crate::turn::title(&question),
                cwd: folder.to_string_lossy().into_owned(),
                ..Default::default()
            }
        };
        let key = session.key.clone();
        let _guard = self.lock(key.clone())?;
        let id = key.split_once(':').context("Missing thread.")?.1;
        ensure!(!session.busy, "This request is already running.");
        if !fresh && let Some(api) = api {
            api.resume(id).await?;
        }
        {
            let mut store = self.store.lock();
            ensure!(
                !store.threads.get(&key).is_some_and(|t| t.session.busy),
                "This request is already running."
            );
            let mut row = Row::new(request.into(), display);
            row.prefix = prefix;
            if !file.is_empty()
                && let Some((_, path)) = prompt.rsplit_once("\nShared file: ")
            {
                row.upload = path.into();
            }
            row.file = file;
            row.quote = input.quote;
            row.parent.clone_from(&input.parent);
            let revision = store.version + 1;
            store.feed.track(row, &key, &session.cwd, revision);
            let thread = store.threads.entry(key.clone()).or_default();

            thread.session = session;
            thread.begin(request, &prompt);
            store.changed(&key, true);
        }
        let result = if let Some(api) = api {
            if let Some(text) = goal {
                api.change_goal(id, Action::SetGoal, text, expected)
                    .await
                    .map(|v| self.update_goal(&key, v))
            } else {
                let params = recovery.unwrap_or_else(|| {
                    messages::submission(
                        id,
                        format!("agent-{request}:{}", input.parent),
                        &prompt,
                        image,
                    )
                });
                api.start_turn(params).await.map(|turn_id| {
                    let mut store = self.store.lock();
                    if let Some(run) = store.threads.get_mut(&key).and_then(|t| t.turn.as_mut())
                        && run.busy
                        && run.id == request
                    {
                        run.id = turn_id;
                        run.interruptible = true;
                        store.changed(&key, false);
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
                store.changed(&key, true);
            }
            return Err(error);
        }
        Ok((key, None))
    }
}
