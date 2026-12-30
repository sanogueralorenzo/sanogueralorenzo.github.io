use super::Reply;
use crate::{Host, codex::goals::Goal, sharing};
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
    History,
    Older,
    Directory,
    Archived,
    Archive,
    Unarchive,
    Models,
    SetModel,
    SetDefault,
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
    pub sessions: Vec<String>,
    pub limit: Option<usize>,
    #[serde(default)]
    pub since: u64,
    #[serde(default)]
    pub direct: bool,
    pub session: Option<String>,
    pub settings: Option<crate::turn::ModelSettings>,
    pub change: Option<crate::config::DefaultChange>,
    pub sdp: Option<String>,
    pub route: Option<crate::config::Route>,
    #[serde(default)]
    pub index: usize,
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

    pub approval_id: Option<String>,
    #[serde(default)]
    pub allow: bool,
}

impl Host {
    fn active_session(&self, id: &str) -> Result<String> {
        let store = self.store.lock();
        let row = store.feed.rows.get(id).context("Request unavailable.")?;
        ensure!(
            store.feed.latest.get(&row.key) == Some(&row.id),
            "This action is no longer available."
        );
        Ok(row.key.clone())
    }

    pub async fn handle(self: &Arc<Self>, input: Input) -> Result<Reply> {
        if matches!(input.action, Action::Send | Action::Receipt) {
            return self.deliver(input).await.map(Reply::Delivery);
        }
        if matches!(input.action, Action::Archive | Action::Unarchive) {
            let archive = input.action == Action::Archive;
            let key = if archive {
                let session = input.session.context("Missing conversation.")?;
                if !self.store.lock().feed.latest.contains_key(&session) {
                    self.open_chat(&session).await?;
                }
                if input.key.is_empty() {
                    self.check_archive(&session, input.since).await?;
                } else {
                    ensure!(
                        self.active_session(&input.key)? == session,
                        "Conversation changed."
                    );
                }
                session
            } else {
                input.key
            };
            let host = self.clone();
            tokio::spawn(async move { host.archive(&key, archive).await }).await??;
            return Ok(Reply::Empty {});
        }
        if input.action == Action::SetDefault {
            let change = input
                .change
                .context("Choose a default provider or project.")?;
            let host = self.clone();
            tokio::task::spawn_blocking(move || host.set_default(change)).await??;
            return Ok(Reply::Empty {});
        }
        let key = self.active_session(&input.key)?;
        match input.action {
            Action::Models => return self.models(&key, None).await,
            Action::SetModel => {
                let settings = input
                    .settings
                    .filter(|s| s.model.is_some() || s.effort.is_some())
                    .context("Choose a model or reasoning effort.")?;
                return self.models(&key, Some(settings)).await;
            }
            Action::EditQueued | Action::RemoveQueued | Action::Steer | Action::DismissSteer => {
                let host = self.clone();
                tokio::spawn(async move { host.change_queue(&key, input).await }).await??;
            }
            Action::PauseGoal | Action::ResumeGoal | Action::EditGoal | Action::ClearGoal => {
                let goal = self
                    .change_goal(
                        &key,
                        input.action,
                        &input.text,
                        input.expected_goal.as_ref(),
                    )
                    .await?;
                return Ok(Reply::Goal { goal });
            }
            Action::MarkRead => {
                self.mark_read(
                    &key,
                    input
                        .expected_revision
                        .as_deref()
                        .context("Missing read revision.")?,
                )
                .await?
            }
            Action::Stop | Action::Approve => self.control(&key, input).await?,
            _ => bail!("This action is no longer available."),
        }
        Ok(Reply::Empty {})
    }
}
