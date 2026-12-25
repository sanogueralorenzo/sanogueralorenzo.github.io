use super::Codex;
use crate::{Host, server::Action};
use anyhow::{Context, Result, bail, ensure};
use serde::{Deserialize, Serialize};
use serde_json::json;
use std::sync::Arc;

#[derive(Clone, Deserialize, Serialize, PartialEq)]
#[serde(rename_all = "camelCase")]
pub struct Goal {
    objective: String,
    pub status: String,
    created_at: i64,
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

pub fn command<'a>(question: &'a str, key: &str) -> Result<Option<(Action, &'a str)>> {
    if question.split_whitespace().next() != Some("/goal") {
        return Ok(None);
    }
    let text = question[5..].trim();
    let action = match text {
        "" | "edit" => Action::ShowGoal,
        "clear" => Action::ClearGoal,
        "pause" => Action::PauseGoal,
        "resume" => Action::ResumeGoal,
        _ => Action::SetGoal,
    };
    if action == Action::SetGoal {
        objective(text)?;
    } else {
        ensure!(
            !key.is_empty(),
            "Open a conversation or type /goal followed by an objective."
        );
    }
    Ok(Some((action, text)))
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
        action: Action,
        text: &str,
        expected: Option<&Goal>,
    ) -> Result<Option<Goal>> {
        let current = self.goal(id).await?;
        ensure!(
            current.as_ref() == expected,
            "The goal changed. Review it and try again."
        );
        let status = current.as_ref().map_or("", |g| g.status.as_str());
        ensure!(
            action == Action::SetGoal || current.is_some(),
            "No goal is set for this conversation."
        );
        let mut params = json!({"threadId":id,"origin":"user"});
        match action {
            Action::ClearGoal => {
                self.execute("thread/goal/clear", params).await?;
                return Ok(None);
            }
            Action::SetGoal => {
                params["objective"] = json!(objective(text)?);
                params["status"] = json!("active");
            }
            Action::EditGoal if status != "complete" => {
                params["objective"] = json!(objective(text)?)
            }
            Action::PauseGoal if status == "active" => params["status"] = json!("paused"),
            Action::ResumeGoal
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

impl Host {
    pub async fn change_goal(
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

    pub fn update_goal(&self, key: &str, goal: Option<Goal>) {
        let mut store = self.store.lock();
        if let Some(t) = store.threads.get_mut(key)
            && t.goal != goal
        {
            t.goal = goal;
            let home = !t.session.busy;
            store.changed(key, home);
        }
    }
}
