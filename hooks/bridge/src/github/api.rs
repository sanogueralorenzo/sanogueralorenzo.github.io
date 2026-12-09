use serde::Deserialize;
use serde_json::{Value, json};
use std::{
    io::{Seek, Write},
    path::Path,
    process::Stdio,
    time::Duration,
};
use tokio::{process::Command, time::timeout};

#[derive(Deserialize)]
pub struct User {
    pub login: String,
}

#[derive(Deserialize)]
pub struct Comment {
    pub id: u64,
    pub user: Option<User>,
    pub body: Option<String>,
    pub html_url: String,
    pub created_at: String,
    pub in_reply_to_id: Option<u64>,
    pub path: Option<String>,
    pub line: Option<u32>,
    pub original_line: Option<u32>,
    pub diff_hunk: Option<String>,
}

#[derive(Deserialize)]
pub struct Review {
    pub user: User,
    pub submitted_at: Option<String>,
    pub state: String,
}

#[derive(Deserialize)]
pub struct Pull {
    pub title: String,
    pub body: Option<String>,
    pub head: Head,
}

#[derive(Deserialize)]
pub struct Head {
    pub sha: String,
    #[serde(rename = "ref")]
    pub branch: String,
}

pub async fn run(
    program: &str,
    args: &[&str],
    cwd: Option<&Path>,
    input: Option<&Value>,
) -> Result<String, String> {
    let mut command = Command::new(program);
    command
        .args(args)
        .kill_on_drop(true)
        .env("GH_PROMPT_DISABLED", "1")
        .env("GIT_TERMINAL_PROMPT", "0")
        .stdin(Stdio::null());
    if let Some(cwd) = cwd {
        command.current_dir(cwd);
    }
    if let Some(input) = input {
        let mut file = tempfile::tempfile().map_err(|_| "Cannot prepare GitHub reply")?;
        file.write_all(input.to_string().as_bytes())
            .map_err(|_| "Cannot prepare GitHub reply")?;
        file.rewind().map_err(|_| "Cannot prepare GitHub reply")?;
        command.stdin(Stdio::from(file));
    }
    let output = timeout(Duration::from_secs(90), command.output())
        .await
        .map_err(|_| format!("{program} timed out"))?
        .map_err(|_| format!("Cannot run {program}"))?;
    if !output.status.success() {
        return Err(format!("{program} failed"));
    }
    String::from_utf8(output.stdout).map_err(|_| format!("{program} returned invalid output"))
}

async fn gh(args: &[&str], endpoint: &str, body: Option<&Value>) -> Result<String, String> {
    let mut command = vec!["api", "--hostname", "github.com"];
    command.extend_from_slice(args);
    command.push(endpoint);
    run("gh", &command, None, body).await.map_err(|_| {
        "GitHub API request failed. Check `gh auth status` and repository access.".into()
    })
}

pub async fn get<T: serde::de::DeserializeOwned>(endpoint: &str) -> Result<T, String> {
    let output = gh(&[], endpoint, None).await?;
    serde_json::from_str(&output).map_err(|_| "Invalid GitHub API response".into())
}

pub async fn comments(endpoint: &str) -> Result<Vec<Comment>, String> {
    let output = gh(&["--paginate", "--slurp"], endpoint, None).await?;
    let pages: Vec<Vec<Comment>> =
        serde_json::from_str(&output).map_err(|_| "Invalid GitHub comments response")?;
    Ok(pages.into_iter().flatten().collect())
}

pub async fn post(endpoint: &str, body: &str) -> Result<u64, String> {
    let output = gh(
        &["--method", "POST", "--input", "-"],
        endpoint,
        Some(&json!({"body":body})),
    )
    .await?;
    serde_json::from_str::<Value>(&output)
        .ok()
        .and_then(|value| value["id"].as_u64())
        .filter(|id| *id > 0)
        .ok_or_else(|| "GitHub did not confirm the reply ID".into())
}
