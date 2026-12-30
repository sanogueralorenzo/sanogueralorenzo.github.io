use super::{
    Command, Registry, custom,
    errors::{HookError, WorkResult},
    reply::Reply,
};
use agent_engine::Execution;
use tokio::sync::watch;

pub type Cancel = watch::Sender<bool>;
pub async fn cancelled(cancel: &Cancel) {
    let mut receiver = cancel.subscribe();
    if !*receiver.borrow_and_update() {
        let _ = receiver.changed().await;
    }
}

impl Registry {
    pub async fn execute(
        &self,
        input: Execution<'_>,
        cancel: &Cancel,
        checkpoint: impl FnMut(&str),
    ) -> WorkResult<Reply> {
        let native = match &self.entries[input.command] {
            Command::Custom(custom) => {
                return custom::execute(
                    custom,
                    input.prompt,
                    input.cwd,
                    input.session,
                    input.title,
                    cancel,
                    checkpoint,
                )
                .await;
            }
            Command::Native(spec) => spec,
        };
        let codex = native.provider == "codex";
        let provider = if codex { "Codex" } else { "Claude" };
        let (session, answer) = self
            .executor
            .execute(input, cancel.subscribe(), checkpoint)
            .await
            .map_err(|e| HookError::from_parts(classify(&format!("{e:#}")), provider))?;
        let answer = answer.trim();
        if answer.is_empty() || answer.chars().count() > 12000 {
            return Err(HookError::from_parts(
                if answer.is_empty() {
                    "invalid_response"
                } else {
                    "output_limit"
                },
                provider,
            ));
        }
        let url = if codex {
            format!("codex://threads/{session}")
        } else {
            format!("claude://resume?session={session}")
        };
        Ok(Reply {
            session,
            answer: answer.to_owned(),
            chat_url: Some(url),
        })
    }
}

fn classify(message: &str) -> &'static str {
    let text = message.to_ascii_lowercase();
    for (code, markers) in [
        ("cancelled", &["cancelled"][..]),
        (
            "disconnected",
            &["codex disconnected", "claude disconnected"],
        ),
        ("daemon", &["start the codex daemon"]),
        (
            "session_busy",
            &[
                "active writer",
                "already working",
                "already running",
                "active in another",
                "working on this elsewhere",
            ],
        ),
        (
            "auth_required",
            &[
                "token expired",
                "token has expired",
                "oauth token",
                "authentication_error",
                "invalid api key",
                "not logged in",
                "please run /login",
                "unauthorized",
                "401",
            ],
        ),
        (
            "usage_limit",
            &[
                "rate_limit",
                "rate limit",
                "usage limit",
                "credit balance",
                "quota exceeded",
                "429",
            ],
        ),
        (
            "permission_required",
            &[
                "permission denied",
                "requires approval",
                "approval required",
                "not trusted",
            ],
        ),
        (
            "session_invalid",
            &[
                "session not found",
                "no conversation found",
                "invalid session",
                "thread not found",
                "no rollout found",
            ],
        ),
        ("timeout", &["timed out", "did not respond"]),
        ("workspace_missing", &["workspace missing"]),
        ("missing_cli", &["no such file or directory"]),
    ] {
        if markers.iter().any(|marker| text.contains(marker)) {
            return code;
        }
    }
    "command_failed"
}
