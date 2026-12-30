use super::Codex;
use crate::Engine;
use anyhow::{Context, Result, bail, ensure};
use serde::{Deserialize, Serialize};
use serde_json::json;
use std::sync::Arc;

#[derive(Clone, Copy, PartialEq)]
pub enum GoalAction<'a> {
    Show,
    Set(&'a str),
    Edit(&'a str),
    Pause,
    Resume,
    Clear,
}

#[derive(Clone, Deserialize, Serialize, PartialEq)]
#[serde(rename_all = "camelCase")]
pub struct Goal {
    pub objective: String,
    pub status: String,
    pub created_at: i64,
}

#[derive(Deserialize)]
struct Reply {
    goal: Option<Goal>,
}

fn objective(text: &str) -> Result<&str> {
    ensure!(
        !text.trim().is_empty() && text.encode_utf16().count() <= 4000,
        "Enter a goal up to 4,000 characters."
    );
    Ok(text.trim())
}

pub fn command<'a>(question: &'a str, key: &str) -> Result<Option<GoalAction<'a>>> {
    if question.split_whitespace().next() != Some("/goal") {
        return Ok(None);
    }
    let text = question[5..].trim();
    let action = match text {
        "" | "edit" => GoalAction::Show,
        "clear" => GoalAction::Clear,
        "pause" => GoalAction::Pause,
        "resume" => GoalAction::Resume,
        _ => GoalAction::Set(objective(text)?),
    };
    if !matches!(action, GoalAction::Set(_)) {
        ensure!(!key.is_empty(), "Type /goal followed by an objective.");
    }
    Ok(Some(action))
}

impl Codex {
    pub async fn goal(self: &Arc<Self>, id: &str) -> Result<Option<Goal>> {
        Ok(self
            .request::<Reply>("thread/goal/get", json!({"threadId":id}))
            .await?
            .goal)
    }
    pub async fn change_goal(
        self: &Arc<Self>,
        id: &str,
        action: GoalAction<'_>,
        expected: Option<&Goal>,
    ) -> Result<Option<Goal>> {
        let current = self.goal(id).await?;
        if action == GoalAction::Show {
            return Ok(current);
        }
        ensure!(
            current.as_ref() == expected,
            "The goal changed. Review it and try again."
        );
        let status = current.as_ref().map_or("", |g| g.status.as_str());
        ensure!(
            matches!(action, GoalAction::Set(_)) || current.is_some(),
            "No goal is set for this conversation."
        );
        let mut params = json!({"threadId":id,"origin":"user"});
        match action {
            GoalAction::Clear => {
                self.execute("thread/goal/clear", params).await?;
                return Ok(None);
            }
            GoalAction::Set(text) => {
                params["objective"] = json!(objective(text)?);
                params["status"] = json!("active");
            }
            GoalAction::Edit(text) if status != "complete" => {
                params["objective"] = json!(objective(text)?)
            }
            GoalAction::Pause if status == "active" => params["status"] = json!("paused"),
            GoalAction::Resume
                if matches!(
                    status,
                    "paused" | "blocked" | "usageLimited" | "budgetLimited"
                ) =>
            {
                params["status"] = json!("active")
            }
            _ => bail!("This goal action is unavailable."),
        }
        Ok(self.request::<Reply>("thread/goal/set", params).await?.goal)
    }
}

impl Engine {
    pub async fn change_goal(
        &self,
        key: &str,
        action: GoalAction<'_>,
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
            .context("Request no longer available.")?
            .session
            .busy;
        if action == GoalAction::Resume && !busy {
            api.resume(id).await?;
        }
        let goal = api.change_goal(id, action, expected).await?;
        self.update_goal(key, goal.clone());
        Ok(goal)
    }

    pub(crate) fn update_goal(&self, key: &str, goal: Option<Goal>) {
        let mut store = self.store.lock();
        if let Some(t) = store.threads.get_mut(key)
            && (t.goal != goal || goal.is_none() && t.goal_status.is_some())
        {
            t.set_goal(goal);
            store.activity_changed(key);
        }
    }
}
