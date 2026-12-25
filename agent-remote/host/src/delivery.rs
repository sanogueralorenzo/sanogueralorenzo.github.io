use crate::{
    Host, claude,
    codex::{goals, messages},
    sharing,
    turn::Session,
};
use anyhow::{Context, Result, anyhow, bail, ensure};
use goals::Goal;
use serde::Deserialize;
use serde_json::{Value, json};
use std::{
    collections::HashMap,
    sync::Arc,
    time::{Duration, Instant},
};
use tokio::sync::watch;
use uuid::Uuid;

#[derive(Clone, Copy, Deserialize, PartialEq)]
#[serde(rename_all = "camelCase")]
pub enum Action {
    Pair,
    Disconnect,
    Home,
    Watch,
    Attention,
    Send,
    Queue,
    Receipt,
    Approve,
    Stop,
    EditQueued,
    RemoveQueued,
    Steer,
    EditGoal,
    PauseGoal,
    ResumeGoal,
    ClearGoal,
    #[serde(skip)]
    ShowGoal,
    #[serde(skip)]
    SetGoal,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct Input {
    pub action: Action,
    #[serde(default)]
    pub key: String,
    #[serde(default)]
    pub code: String,
    #[serde(default)]
    pub home_version: u64,
    #[serde(default)]
    pub force: bool,
    #[serde(default)]
    pub text: String,
    pub turn: Option<String>,
    pub queued_id: Option<String>,
    pub expected_text: Option<String>,
    request: Option<String>,
    expected_goal: Option<Goal>,
    shared: Option<sharing::Shared>,
    project: Option<String>,
    provider: Option<String>,
    approval_id: Option<String>,
    #[serde(default)]
    allow: bool,
}

type Receipt = std::result::Result<(String, Option<Goal>), String>;
pub type Receipts = HashMap<String, (Instant, watch::Receiver<Option<Receipt>>)>;
struct Lock<'a>(&'a Host, String);
impl Drop for Lock<'_> {
    fn drop(&mut self) {
        self.0.locks.lock().remove(&self.1);
    }
}

impl Host {
    fn lock(&self, key: String) -> Result<Lock<'_>> {
        ensure!(
            self.locks.lock().insert(key.clone()),
            "Another change is in progress. Review and try again."
        );
        Ok(Lock(self, key))
    }
    async fn deliver(self: &Arc<Self>, mut input: Input) -> Result<Value> {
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
                ensure!(
                    input.action != Action::Receipt,
                    "Delivery unconfirmed. Your draft is still here."
                );
                let (tx, rx) = watch::channel(None);
                receipts.insert(request.clone(), (Instant::now(), rx.clone()));
                let host = self.clone();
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
        let (key, goal) = result.map_err(|e| anyhow!(e))?;
        let store = self.store.lock();
        Ok(json!({"session":store.threads.get(&key).map(|t|&t.session),"goal":goal}))
    }

    async fn change_goal(
        &self,
        key: &str,
        action: Action,
        text: &str,
        expected: Option<&Goal>,
    ) -> Result<Option<Goal>> {
        let _guard = self.lock(key.into())?;
        let (provider, id) = key.split_once(':').context("Missing thread.")?;
        let api = self
            .codex
            .get(provider)
            .context("This goal action is unavailable.")?;
        let busy = self
            .store
            .lock()
            .threads
            .get(key)
            .context("Session no longer available.")?
            .session
            .busy;
        if action == Action::ResumeGoal && !busy {
            api.resume(id).await?;
        }
        let goal = api.change_goal(id, action, text, expected).await?;
        self.update_goal(key, goal.clone());
        Ok(goal)
    }

    async fn send(self: &Arc<Self>, input: Input, request: &str) -> Result<(String, Option<Goal>)> {
        let shared = input.shared;
        let expected = input.expected_goal.as_ref();
        let key = input.key.as_str();
        let fresh = key.is_empty();
        let queue = input.action == Action::Queue;
        ensure!(!queue || !fresh, "Choose a thread to queue a message.");
        let (name, folder, question) = self.config.destination(
            key,
            input.provider.as_deref(),
            input.project.as_deref(),
            &input.text,
        )?;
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
            "That thread is unavailable. Describe the work again."
        );
        ensure!(shared.is_none() || api.is_some(), "Sharing requires Codex.");
        let goal = if let Some(api) = api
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
        let (prompt, image) = sharing::attach(&self.access.0, question, shared).await?;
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
            let api = api.context("Sharing requires Codex.")?;
            let id = key.split_once(':').context("Missing thread.")?.1;
            let params =
                messages::submission(id, format!("remote-queue-{request}"), &prompt, image);
            api.execute("thread/queue/add", params).await?;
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
            let title = goal.unwrap_or(&prompt).to_owned();
            Session {
                key: format!("{name}:{id}"),
                title,
                cwd: folder.to_string_lossy().into_owned(),
                ..Default::default()
            }
        };
        let key = session.key.clone();
        let _guard = self.lock(key.clone())?;
        let id = key.split_once(':').context("Missing thread.")?.1;
        ensure!(!session.busy, "This session is already working.");
        if !fresh && let Some(api) = api {
            api.resume(id).await?;
        }
        let previous = {
            let mut store = self.store.lock();
            let thread = store.threads.entry(key.clone()).or_default();
            ensure!(!thread.session.busy, "This session is already working.");
            thread.session = session;
            let previous = thread.begin(request, &prompt);
            store.changed(&key, true);
            previous
        };
        let result = if let Some(api) = api {
            if let Some(text) = goal {
                api.change_goal(id, Action::SetGoal, text, expected)
                    .await
                    .map(|v| self.update_goal(&key, v))
            } else {
                let params = messages::submission(id, format!("remote-{request}"), &prompt, image);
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
                if goal.is_some() {
                    t.turn = previous;
                    if fresh {
                        store.threads.remove(&key);
                    }
                }
                store.changed(&key, true);
            }
            return Err(error);
        }
        Ok((key, None))
    }

    pub async fn handle(self: &Arc<Self>, input: Input) -> Result<Value> {
        let action = input.action;
        if matches!(action, Action::Send | Action::Queue | Action::Receipt) {
            return self.deliver(input).await;
        }
        let key = input.key.as_str();
        if matches!(
            action,
            Action::PauseGoal | Action::ResumeGoal | Action::EditGoal | Action::ClearGoal
        ) {
            return Ok(
                json!({"goal":self.change_goal(key,action,&input.text,input.expected_goal.as_ref()).await?}),
            );
        }
        let (name, id) = key.split_once(':').context("Missing thread.")?;
        let local = {
            let mut store = self.store.lock();
            let thread = store
                .threads
                .get_mut(key)
                .context("Session no longer available.")?;
            let run = thread
                .turn
                .as_mut()
                .context("This action is no longer available.")?;
            if action == Action::Approve {
                ensure!(
                    run.approvals
                        .front()
                        .is_some_and(|a| input.approval_id.as_deref() == Some(&a.id)),
                    "This approval is no longer available."
                );
                let approval = run.approvals.pop_front().unwrap();
                thread.session.waiting = !run.approvals.is_empty();
                let _ = approval.reply.send(input.allow);
                store.changed(key, true);
                return Ok(json!({}));
            }
            ensure!(
                input.turn.as_deref() == Some(&run.id),
                "This action is no longer available."
            );
            if action == Action::Stop
                && let Some(stop) = run.interrupt.take()
            {
                let _ = stop.send(());
                store.changed(key, false);
                return Ok(json!({}));
            }
            ensure!(
                run.can_stop()
                    || run.stopped && matches!(action, Action::EditQueued | Action::RemoveQueued),
                "This action is no longer available."
            );
            run.local
        };
        let api = self
            .codex
            .get(name)
            .context("This action is no longer available.")?;
        if action == Action::Stop {
            api.execute("turn/interrupt", json!({"threadId":id,"turnId":input.turn}))
                .await?;
            if !local {
                let mut store = self.store.lock();
                if let Some(t) = store.threads.get_mut(key)
                    && t.turn
                        .as_ref()
                        .is_some_and(|r| input.turn.as_deref() == Some(&r.id) && !r.local)
                {
                    t.turn = None;
                    store.changed(key, false);
                }
            }
        } else if matches!(
            action,
            Action::EditQueued | Action::RemoveQueued | Action::Steer
        ) && let Some(queued_id) = &input.queued_id
        {
            let _guard = self.lock(format!("{key}:{queued_id}"))?;
            if let Some(text) = api.change_queue(id, &input).await? {
                let mut store = self.store.lock();
                if let Some(run) = store.threads.get_mut(key).and_then(|t| t.turn.as_mut())
                    && input.turn.as_deref() == Some(&run.id)
                    && !run.question.is_empty()
                {
                    run.steers.push(text);
                    store.changed(key, false);
                }
            }
        } else {
            bail!("This action is no longer available.")
        }
        Ok(json!({}))
    }
}
