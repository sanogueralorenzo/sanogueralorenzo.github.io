use super::Codex;
use anyhow::{Result, bail, ensure};
use serde_json::{Value, json};
use std::sync::Arc;

pub fn same(a: &Value, b: &Value) -> bool {
    ["status", "createdAt", "objective"]
        .iter()
        .all(|&k| a[k] == b[k])
}

fn objective(text: &str) -> Result<&str> {
    ensure!(
        !text.trim().is_empty() && text.encode_utf16().count() <= 4000,
        "Enter a goal up to 4,000 characters."
    );
    Ok(text.trim())
}

pub fn command(question: &str, input: &Value) -> Result<Option<Value>> {
    if question.split_whitespace().next() != Some("/goal") {
        return Ok(None);
    }
    let text = question[5..].trim();
    let action = match text {
        "" | "edit" => "showGoal",
        "clear" => "clearGoal",
        "pause" => "pauseGoal",
        "resume" => "resumeGoal",
        _ => "setGoal",
    };
    if action == "setGoal" {
        objective(text)?;
    } else {
        ensure!(
            input["key"].as_str().is_some_and(|s| !s.is_empty()),
            "Open a conversation or type /goal followed by an objective."
        );
    }
    Ok(Some(
        json!({"action":action,"expectedGoal":input["expectedGoal"],"text":text}),
    ))
}

impl Codex {
    pub async fn goal(self: &Arc<Self>, id: &str) -> Result<Value> {
        Ok(self
            .request("thread/goal/get", json!({"threadId":id}))
            .await?["goal"]
            .take())
    }
    pub async fn change_goal(self: &Arc<Self>, id: &str, cmd: &Value) -> Result<Value> {
        let current = self.goal(id).await?;
        ensure!(
            same(&current, &cmd["expectedGoal"]),
            "The goal changed. Review it and try again."
        );
        let action = cmd["action"].as_str().unwrap_or_default();
        let status = current["status"].as_str().unwrap_or_default();
        let text = cmd["text"].as_str().unwrap_or_default();
        ensure!(
            action == "setGoal" || !current.is_null(),
            "No goal is set for this conversation."
        );
        let mut params = json!({"threadId":id,"origin":"user"});
        match action {
            "clearGoal" => {
                self.request("thread/goal/clear", params).await?;
                return Ok(Value::Null);
            }
            "setGoal" => {
                params["objective"] = json!(objective(text)?);
                params["status"] = json!("active");
            }
            "editGoal" if status != "complete" => params["objective"] = json!(objective(text)?),
            "pauseGoal" if status == "active" => params["status"] = json!("paused"),
            "resumeGoal"
                if matches!(
                    status,
                    "paused" | "blocked" | "usageLimited" | "budgetLimited"
                ) =>
            {
                params["status"] = json!("active")
            }
            _ => bail!("This goal action is unavailable."),
        }
        Ok(self.request("thread/goal/set", params).await?["goal"].take())
    }
}
