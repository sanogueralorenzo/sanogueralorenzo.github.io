use super::Reply;
use crate::Host;
use crate::{codex::goals::Goal, sharing};
use anyhow::{Context, Result, bail, ensure};
use serde::Deserialize;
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
    Models,
    SetModel,
    MarkRead,
    Pin,
    Message,
    Progress,
    Image,
    File,
    OpenFile,
    Watch,
    Voice,

    Send,
    Queue,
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
    pub limit: Option<usize>,
    #[serde(default)]
    pub since: u64,
    pub session: Option<String>,
    #[serde(default)]
    pub timeline: bool,
    pub settings: Option<crate::turn::ModelSettings>,
    pub sdp: Option<String>,
    pub route: Option<crate::config::Route>,
    #[serde(default)]
    pub index: usize,
    #[serde(default)]
    pub text: String,
    pub turn: Option<String>,
    #[serde(skip)]
    pub follow_up_to: Option<String>,
    pub recovery_id: Option<String>,
    pub queued_id: Option<String>,
    pub expected_text: Option<String>,
    pub expected_revision: Option<String>,
    pub request: Option<String>,
    pub expected_goal: Option<Goal>,
    pub shared: Option<sharing::Shared>,

    pub approval_id: Option<String>,
    #[serde(default)]
    pub allow: bool,
}

impl Host {
    pub fn conversation(&self, input: &mut Input) -> Result<()> {
        let store = self.store.lock();
        input.key = if let Some(key) = input.session.take() {
            key
        } else if !input.key.is_empty() {
            store.feed.row(&input.key)?.key.clone()
        } else if let Some(row) = store.feed.recent().next() {
            row.key.clone()
        } else {
            return Ok(());
        };
        let thread = store
            .threads
            .get(&input.key)
            .context("Conversation unavailable. Select it again before sending.")?;
        if input.text.split_whitespace().next() == Some("/goal") {
            input.expected_goal = thread.goal.clone();
            return Ok(());
        }
        ensure!(!thread.needs_sync(), "Reconnecting. Try again shortly.");
        if thread.session.busy {
            ensure!(
                thread.owned(),
                "Wait for the other client to finish this request."
            );
            ensure!(
                input.key.starts_with("codex"),
                "Wait for the answer or stop this request first."
            );
            let request = store
                .feed
                .latest
                .get(&input.key)
                .context("Request unavailable.")?;
            input.follow_up_to = Some(request.clone());
        }
        Ok(())
    }

    pub async fn handle(self: &Arc<Self>, mut input: Input) -> Result<Reply> {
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
            return Ok(Reply::Text { text: draft });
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
            Action::Send | Action::Queue | Action::Receipt => {
                return self.deliver(input).await.map(Reply::Delivery);
            }
            Action::Models => return self.models(&input.key, None).await,
            Action::SetModel => {
                let settings = input
                    .settings
                    .filter(|s| s.model.is_some() || s.effort.is_some())
                    .context("Choose a model or reasoning effort.")?;
                return self.models(&input.key, Some(settings)).await;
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
                return Ok(Reply::Goal { goal });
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
        Ok(Reply::Empty {})
    }
}
