#[derive(Debug, thiserror::Error)]
#[error(transparent)]
pub struct ExecutionError(#[from] anyhow::Error);

impl ExecutionError {
    pub fn code(&self) -> &'static str {
        let text = format!("{:#}", self.0).to_ascii_lowercase();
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
}
