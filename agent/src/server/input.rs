use crate::Host;
use crate::{codex::goals::Goal, sharing};
use anyhow::{Context, Result, bail, ensure};
use serde::Deserialize;
use serde_json::{Value, json};
use std::sync::Arc;

#[derive(Clone, Copy, Deserialize, PartialEq)]
#[serde(rename_all = "camelCase")]
pub enum Action {
    Pair,
    Disconnect,
    Notifications,
    Subscribe,
    Draft,
    History,
    Directory,
    Chat,
    MarkRead,
    Pin,
    Message,
    Image,
    File,
    OpenFile,
    Watch,
    Voice,

    Send,
    Queue,
    Redirect,
    Receipt,
    Approve,
    Stop,
    EditQueued,
    RemoveQueued,
    Steer,
    DismissSteer,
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
    pub subscription: Option<web_push::SubscriptionInfo>,
    #[serde(default)]
    pub code: String,
    #[serde(default)]
    pub before: String,
    #[serde(default)]
    pub since: u64,
    pub session: Option<String>,
    pub sdp: Option<String>,
    pub route: Option<crate::config::Route>,
    #[serde(default)]
    pub index: usize,
    #[serde(default)]
    pub reply_to_user: bool,
    #[serde(skip)]
    pub quote: String,
    #[serde(default)]
    pub text: String,
    pub turn: Option<String>,
    pub recovery_id: Option<String>,
    pub queued_id: Option<String>,
    pub expected_text: Option<String>,
    pub expected_revision: Option<String>,
    pub request: Option<String>,
    pub expected_goal: Option<Goal>,
    pub shared: Option<sharing::Shared>,

    #[serde(skip)]
    pub parent: String,

    pub approval_id: Option<String>,
    #[serde(default)]
    pub allow: bool,
}

const GO_AHEAD: &str = "Yes, go ahead.";

impl Host {
    pub async fn conversation(&self, input: &mut Input) -> Result<()> {
        if let Some(key) = input.session.take() {
            let store = self.store.lock();
            let thread = store
                .threads
                .get(&key)
                .context("Conversation unavailable. Select it again before sending.")?;
            input.key = key;
            return route(input, thread);
        }
        let explicit = !input.key.is_empty();
        let reaction = explicit && input.text.trim() == GO_AHEAD && input.shared.is_none();
        let resolved = if reaction {
            Some(self.store.lock().feed.row(&input.key)?.clone())
        } else if explicit {
            Some(self.message(&input.key).await?)
        } else {
            None
        };
        let store = self.store.lock();
        let row = if let Some(row) = &resolved {
            row
        } else {
            let Some(row) = store.feed.recent().next() else {
                return Ok(());
            };
            row
        };
        input.key = row.key.clone();
        if explicit {
            input.parent = row.id.clone();
        }
        if explicit && !reaction {
            if input.reply_to_user {
                input.quote.clone_from(&row.text);
            } else if store.feed.latest.get(&row.key) != Some(&row.id) {
                let source = if row.answer.is_empty() {
                    &row.text
                } else {
                    &row.answer
                };
                input.quote = source.chars().take(8000).collect();
            }
        }
        route(
            input,
            store
                .threads
                .get(&row.key)
                .context("Conversation unavailable.")?,
        )
    }

    pub async fn handle(self: &Arc<Self>, mut input: Input) -> Result<Value> {
        if input.action == Action::Draft {
            let _guard = self.access.lock()?;
            let path = self.access.0.join("unsent-draft.txt");
            let draft = if path.exists() {
                std::fs::read_to_string(&path)?
            } else {
                String::new()
            };
            if input.allow && !draft.is_empty() && draft == input.text {
                std::fs::remove_file(path)?;
            }
            return Ok(json!({"text":draft}));
        }
        if !matches!(input.action, Action::Send | Action::Receipt) {
            let store = self.store.lock();
            let row = store
                .feed
                .rows
                .get(&input.key)
                .context("Request unavailable.")?;
            ensure!(
                store.feed.latest.get(&row.key) == Some(&row.id),
                "This action is no longer available."
            );
            input.key = row.key.clone();
        }
        match input.action {
            Action::Send | Action::Queue | Action::Redirect | Action::Receipt => {
                return self.deliver(input).await;
            }
            Action::EditQueued | Action::RemoveQueued | Action::Steer | Action::DismissSteer => {
                let host = self.clone();
                tokio::spawn(async move { host.change_queue(input).await }).await??;
            }
            Action::PauseGoal | Action::ResumeGoal | Action::EditGoal | Action::ClearGoal => {
                let goal = self
                    .change_goal(
                        &input.key,
                        input.action,
                        &input.text,
                        input.expected_goal.as_ref(),
                    )
                    .await?;
                return Ok(json!({"goal":goal}));
            }
            Action::MarkRead => {
                self.mark_read(
                    &input.key,
                    input
                        .expected_revision
                        .as_deref()
                        .context("Missing read revision.")?,
                )
                .await?
            }
            Action::Stop | Action::Approve => self.control(input).await?,
            _ => bail!("This action is no longer available."),
        }
        Ok(json!({}))
    }
}
fn route(input: &mut Input, t: &crate::turn::Thread) -> Result<()> {
    if input.text.split_whitespace().next() == Some("/goal") {
        input.expected_goal = t.goal.clone();
    } else {
        ensure!(!t.needs_sync(), "Reconnecting. Try again shortly.");
        if t.session.busy {
            ensure!(
                t.owned(),
                "Wait for the other client to finish this request."
            );
            ensure!(
                input.key.starts_with("codex"),
                "Wait for the answer or stop this request first."
            );
            input.action = Action::Queue;
            input.turn = t.turn.as_ref().map(|r| r.id.clone());
        }
    }
    Ok(())
}
