use super::Reply;
use crate::server::Host;
use agent_engine::{
    Control, DefaultChange, Delivery, Destination, Goal, GoalAction, ModelSettings, Models,
    QueueAction, QueueChange, Route, SendMessage, Shared,
};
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
    Suggestion,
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
    #[serde(default)]
    pub since: u64,
    #[serde(default)]
    pub direct: bool,
    #[serde(default)]
    pub select: bool,
    pub session: Option<String>,
    pub settings: Option<ModelSettings>,
    pub change: Option<DefaultChange>,
    pub sdp: Option<String>,
    pub route: Option<Route>,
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
    #[serde(default)]
    pub shared: Vec<Shared>,

    pub approval_id: Option<String>,
    #[serde(default)]
    pub allow: bool,
}

impl Host {
    pub(super) fn session_for(&self, id: &str) -> Result<String> {
        self.engine.read(|store| {
            store
                .exchange(id)
                .map(|row| row.key.clone())
                .context("Original message unavailable.")
        })
    }

    fn active_session(&self, id: &str) -> Result<String> {
        self.engine.read(|store| {
            let row = store.exchange(id).context("Request unavailable.")?;
            ensure!(
                store
                    .latest(&row.key)
                    .is_some_and(|latest| latest.id == row.id),
                "This action is no longer available."
            );
            Ok(row.key.clone())
        })
    }

    pub(super) async fn suggestion(&self, id: &str) -> Option<String> {
        let selected = self.engine.read(|store| {
            store
                .exchange(id)
                .is_some_and(|row| store.subscribed(&row.key))
        });
        if !selected {
            return None;
        }
        self.next_turn
            .suggest(&self.engine, id)
            .await
            .ok()
            .flatten()
    }

    async fn deliver(&self, input: Input) -> Result<Delivery> {
        let request = input.request.context("Missing message ID.")?;
        if input.action == Action::Receipt {
            return self.engine.receipt(request).await;
        }
        let destination = if let Some(route) = input.route {
            Destination::New(route)
        } else if !input.direct && input.key.is_empty() {
            Destination::Shortcut(input.session)
        } else if let Some(session) = input.session {
            Destination::Session(session)
        } else if !input.key.is_empty() {
            if self.engine.read(|store| store.recent().next().is_none()) {
                self.engine.recent().await;
            }
            Destination::Session(self.session_for(&input.key)?)
        } else {
            Destination::Latest
        };
        self.engine
            .send(
                request,
                SendMessage {
                    destination,
                    text: input.text,
                    shared: input.shared,
                    recovery_id: input.recovery_id,
                },
            )
            .await
    }

    async fn models(&self, key: &str, change: Option<ModelSettings>) -> Result<Reply> {
        Ok(match self.engine.models(key, change).await? {
            Models::Available {
                models,
                model,
                effort,
            } => Reply::Models {
                models,
                model,
                effort,
            },
            Models::Settings(settings) => Reply::Settings(settings),
        })
    }

    pub async fn handle(self: &Arc<Self>, input: Input) -> Result<Reply> {
        if matches!(input.action, Action::Send | Action::Receipt) {
            return self.deliver(input).await.map(Reply::Delivery);
        }
        if matches!(input.action, Action::Archive | Action::Unarchive) {
            let archive = input.action == Action::Archive;
            let key = if archive {
                let session = input.session.context("Missing conversation.")?;
                if self.engine.read(|store| store.latest(&session).is_none()) {
                    self.engine.open_chat(&session).await?;
                }
                if input.key.is_empty() {
                    self.engine.check_archive(&session, input.since).await?;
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
            tokio::spawn(async move {
                host.engine.archive(&key, archive).await?;
                if archive {
                    host.selections.archived(&key);
                }
                Ok::<_, anyhow::Error>(())
            })
            .await??;
            return Ok(Reply::Empty {});
        }
        if input.action == Action::SetDefault {
            let change = input
                .change
                .context("Choose a default provider or project.")?;
            let host = self.engine.clone();
            tokio::task::spawn_blocking(move || host.set_default(change)).await??;
            return Ok(Reply::Empty {});
        }
        let key = match input.action {
            Action::EditQueued
            | Action::RemoveQueued
            | Action::PauseGoal
            | Action::ResumeGoal
            | Action::EditGoal
            | Action::ClearGoal => input.session.context("Missing conversation.")?,
            _ => self.active_session(&input.key)?,
        };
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
                let host = self.engine.clone();
                let change = if input.action == Action::DismissSteer {
                    QueueChange::Dismiss {
                        recovery_id: input.recovery_id.context("Missing message.")?,
                    }
                } else {
                    QueueChange::Update {
                        queued_id: input.queued_id.context("Missing message.")?,
                        expected_text: input
                            .expected_text
                            .context("That queued message changed. Review it and try again.")?,
                        action: match input.action {
                            Action::EditQueued => QueueAction::Edit(input.text),
                            Action::RemoveQueued => QueueAction::Remove,
                            _ => QueueAction::Steer(input.turn.context("Missing turn.")?),
                        },
                    }
                };
                tokio::spawn(async move { host.change_queue(&key, change).await }).await??;
            }
            Action::PauseGoal | Action::ResumeGoal | Action::EditGoal | Action::ClearGoal => {
                let action = match input.action {
                    Action::PauseGoal => GoalAction::Pause,
                    Action::ResumeGoal => GoalAction::Resume,
                    Action::ClearGoal => GoalAction::Clear,
                    _ => GoalAction::Edit(&input.text),
                };
                let goal = self
                    .engine
                    .change_goal(&key, action, input.expected_goal.as_ref())
                    .await?;
                return Ok(Reply::Goal { goal });
            }
            Action::MarkRead => {
                self.engine
                    .mark_read(
                        &key,
                        input
                            .expected_revision
                            .as_deref()
                            .context("Missing read revision.")?,
                    )
                    .await?
            }
            Action::Stop => {
                self.engine
                    .control(
                        &key,
                        Control::Stop {
                            turn: input.turn.context("This action is no longer available.")?,
                        },
                    )
                    .await?
            }
            Action::Approve => {
                self.engine
                    .control(
                        &key,
                        Control::Approve {
                            id: input
                                .approval_id
                                .context("This approval is no longer available.")?,
                            allow: input.allow,
                        },
                    )
                    .await?
            }
            _ => bail!("This action is no longer available."),
        }
        Ok(Reply::Empty {})
    }
}
