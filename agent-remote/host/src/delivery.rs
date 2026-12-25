use crate::{
    Host, claude,
    codex::{goals, messages},
    sharing,
    turn::Session,
};
use anyhow::{Context, Result, anyhow, bail, ensure};
use serde_json::{Value, json};
use std::{
    collections::HashMap,
    sync::Arc,
    time::{Duration, Instant},
};
use tokio::sync::watch;
use uuid::Uuid;

type Receipt = std::result::Result<(String, Value), String>;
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
    async fn deliver(self: &Arc<Self>, input: Value) -> Result<Value> {
        let request = input["request"]
            .as_str()
            .context("Missing message ID.")?
            .to_owned();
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
                    input["action"] != "receipt",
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

    async fn change_goal(&self, key: &str, input: &Value) -> Result<Value> {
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
        if input["action"] == "resumeGoal" && !busy {
            api.resume(id).await?;
        }
        let goal = api.change_goal(id, input).await?;
        self.update_goal(key, goal.clone());
        Ok(goal)
    }

    async fn send(self: &Arc<Self>, mut input: Value, request: &str) -> Result<(String, Value)> {
        let shared = input["shared"].take();
        let key = input["key"].as_str().unwrap_or_default();
        let fresh = key.is_empty();
        let queue = input["action"] == "queue";
        ensure!(!queue || !fresh, "Choose a thread to queue a message.");
        let (name, folder, question) = self.config.destination(
            key,
            input["provider"].as_str(),
            input["project"].as_str(),
            input["text"].as_str().unwrap_or_default(),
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
        ensure!(shared.is_null() || api.is_some(), "Sharing requires Codex.");
        let goal = if let Some(api) = api
            && let Some(goal) = goals::command(question, &input)?
        {
            ensure!(
                shared.is_null(),
                "Send the attachment separately from the goal."
            );
            if goal["action"] == "showGoal" {
                let goal = api
                    .goal(key.split_once(':').context("Missing thread.")?.1)
                    .await?;
                ensure!(!goal.is_null(), "No goal is set for this conversation.");
                return Ok((key.into(), goal));
            }
            if goal["action"] != "setGoal" || current.as_ref().is_some_and(|s| s.busy) {
                self.change_goal(key, &goal).await?;
                return Ok((key.into(), Value::Null));
            }
            Some(goal)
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
                .is_some_and(|r| r.can_stop() && input["turn"] == r.id);
            ensure!(
                allowed,
                "That turn ended. Review your draft before sending a new message."
            );
            let api = api.context("Sharing requires Codex.")?;
            let id = key.split_once(':').context("Missing thread.")?.1;
            let params = json!({
                "threadId": id,
                "clientUserMessageId": format!("remote-queue-{request}"),
                "input": messages::input(&prompt, image)
            });
            api.request("thread/queue/add", params).await?;
            return Ok((key.into(), Value::Null));
        }
        let session = if let Some(s) = current {
            s
        } else {
            ensure!(folder.is_dir(), "Folder unavailable. Check config.json");
            let id = if let Some(api) = api {
                api.request("thread/start", json!({"cwd":folder,"ephemeral":false}))
                    .await?["thread"]["id"]
                    .as_str()
                    .context("Missing thread id")?
                    .to_owned()
            } else {
                Uuid::new_v4().to_string()
            };
            let title = goal
                .as_ref()
                .and_then(|cmd| cmd["text"].as_str())
                .unwrap_or(&prompt)
                .to_owned();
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
            if let Some(cmd) = &goal {
                api.change_goal(id, cmd)
                    .await
                    .map(|v| self.update_goal(&key, v))
            } else {
                let params = json!({"threadId":id,"clientUserMessageId":format!("remote-{request}"),"input":messages::input(&prompt,image)});
                api.request("turn/start", params).await.map(|v| {
                    let mut store = self.store.lock();
                    if let Some(run) = store.threads.get_mut(&key).and_then(|t| t.turn.as_mut())
                        && run.busy
                        && run.id == request
                        && let Some(id) = v["turn"]["id"].as_str()
                    {
                        run.id = id.into();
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
        Ok((key, Value::Null))
    }

    pub async fn handle(self: &Arc<Self>, input: Value) -> Result<Value> {
        let action = input["action"].as_str().unwrap_or_default();
        if action == "home" {
            self.scan_all().await;
            return Ok(self.home(input["homeVersion"].as_u64().unwrap_or_default()));
        }
        if matches!(action, "send" | "queue" | "receipt") {
            return self.deliver(input).await;
        }
        let key = input["key"].as_str().context("Missing thread.")?;
        if matches!(
            action,
            "pauseGoal" | "resumeGoal" | "editGoal" | "clearGoal"
        ) {
            return Ok(json!({"goal":self.change_goal(key,&input).await?}));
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
            if action == "approve" {
                ensure!(
                    run.approvals
                        .front()
                        .is_some_and(|a| input["approvalId"] == a.id),
                    "This approval is no longer available."
                );
                let approval = run.approvals.pop_front().unwrap();
                thread.session.waiting = !run.approvals.is_empty();
                let _ = approval.reply.send(input["allow"] == true);
                store.changed(key, true);
                return Ok(json!({}));
            }
            ensure!(
                input["turn"] == run.id,
                "This action is no longer available."
            );
            if action == "stop"
                && let Some(stop) = run.interrupt.take()
            {
                let _ = stop.send(());
                store.changed(key, false);
                return Ok(json!({}));
            }
            ensure!(
                run.can_stop() || run.stopped && matches!(action, "editQueued" | "removeQueued"),
                "This action is no longer available."
            );
            run.local
        };
        let api = self
            .codex
            .get(name)
            .context("This action is no longer available.")?;
        if action == "stop" {
            api.request(
                "turn/interrupt",
                json!({"threadId":id,"turnId":input["turn"]}),
            )
            .await?;
            if !local {
                let mut store = self.store.lock();
                if let Some(t) = store.threads.get_mut(key)
                    && t.turn
                        .as_ref()
                        .is_some_and(|r| input["turn"] == r.id && !r.local)
                {
                    t.turn = None;
                    store.changed(key, false);
                }
            }
        } else if matches!(action, "editQueued" | "removeQueued" | "steer")
            && input["queuedId"].is_string()
        {
            let _guard = self.lock(format!("{key}:{}", input["queuedId"]))?;
            if let Some(text) = api.change_queue(id, &input).await? {
                let mut store = self.store.lock();
                if let Some(run) = store.threads.get_mut(key).and_then(|t| t.turn.as_mut())
                    && run.id == input["turn"]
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
