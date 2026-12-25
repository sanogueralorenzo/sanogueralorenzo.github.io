use crate::Host;
use crate::{codex::goals::Goal, sharing};
use anyhow::{Result, bail};
use serde::Deserialize;
use serde_json::{Value, json};
use std::sync::Arc;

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
    #[serde(default)]
    pub code: String,
    #[serde(default)]
    pub home_version: u64,
    #[serde(default)]
    pub force: bool,
    #[serde(default)]
    pub text: String,
    pub turn: Option<String>,
    pub recovery_id: Option<String>,
    pub queued_id: Option<String>,
    pub expected_text: Option<String>,
    pub request: Option<String>,
    pub expected_goal: Option<Goal>,
    pub shared: Option<sharing::Shared>,
    pub project: Option<String>,
    pub provider: Option<String>,
    pub approval_id: Option<String>,
    #[serde(default)]
    pub allow: bool,
}

impl Host {
    pub async fn handle(self: &Arc<Self>, input: Input) -> Result<Value> {
        match input.action {
            Action::Send | Action::Queue | Action::Receipt => return self.deliver(input).await,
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
            Action::Stop | Action::Approve => self.control(input).await?,
            _ => bail!("This action is no longer available."),
        }
        Ok(json!({}))
    }
}
