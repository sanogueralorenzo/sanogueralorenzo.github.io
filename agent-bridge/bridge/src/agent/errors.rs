use serde::Serialize;
use serde_json::Value;

#[derive(Debug, Serialize)]
pub struct HookError {
    pub code: String,
    pub provider: &'static str,
    pub message: String,
}
impl HookError {
    pub fn new(code: &str) -> Self {
        Self::from_parts(code, "Command")
    }
    pub fn from_value(value: &Value) -> Option<Self> {
        let error = value.get("error")?.as_object()?;
        Some(Self::from_parts(
            error.get("code").and_then(Value::as_str).unwrap_or(""),
            error.get("provider").and_then(Value::as_str).unwrap_or(""),
        ))
    }
    pub fn from_parts(mut code: &str, provider: &str) -> Self {
        let (provider, login) = match provider {
            "Claude" => ("Claude", "claude auth login"),
            "Codex" => ("Codex", "codex login"),
            _ => ("Command", "your CLI login command"),
        };
        let message = match code {
            "auth_required" => format!("{provider} login expired or is missing. Run `{login}` on your computer, then send a new request."),
            "usage_limit" => format!("{provider} reached a usage or rate limit. Check your CLI account and retry later."),
            "permission_required" => format!("{provider} needs approval. Open the CLI on your computer to approve the operation, then send a new request."),
            "missing_cli" => format!("{provider} CLI was not found. Install it and run `agent-bridge setup`."),
            "timeout" => format!("{provider} did not respond to a control request. Check the CLI and local bridge, then retry."),
            "cancelled" => "The request was cancelled. Send a new request when the bridge is running.".into(),
            "interrupted" => "The bridge stopped during this request. It was not rerun automatically. Check the saved agent session, then send a follow-up in this thread to continue.".into(),
            "invalid_response" => format!("{provider} returned an invalid response. The adapter must return session_id and answer as JSON."),
            "session_invalid" => format!("{provider} could not resume this session. Start a new thread."),
            "session_busy" => format!("This chat is open in another {provider} client. Continue there or release the session before retrying here."),
            "output_limit" => format!("{provider} produced too much output. Try a smaller request."),
            "context_limit" => "This thread is too large to send to the agent. Start a new thread.".into(),
            "context_changed" => "The agent session changed while thread history was loading. Send the request again to refresh its context.".into(),
            "workspace_missing" => "The configured project directory no longer exists. Update workspace/projects and run `agent-bridge setup`.".into(),
            "worktree_failed" => "Agent Bridge could not prepare the worktree. Check the configured Git checkout and try again.".into(),
            "worktree_main_unavailable" => "Agent Bridge could not fetch origin/main. Check the project's Git remote and access, then try again.".into(),
            _ => {
                code = "command_failed";
                format!("{provider} failed. Run the CLI directly on your computer, then send a new request.")
            }
        };
        Self {
            code: code.into(),
            provider,
            message,
        }
    }
}
pub type WorkResult<T> = Result<T, HookError>;
