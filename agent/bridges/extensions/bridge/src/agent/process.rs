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
                return custom::execute(custom, input, cancel, checkpoint).await;
            }
            Command::Native(spec) => spec,
        };
        let codex = native.provider == "codex";
        let provider = if codex { "Codex" } else { "Claude" };
        let (session, answer) = self
            .executor
            .execute(input, cancel.subscribe(), checkpoint)
            .await
            .map_err(|e| HookError::from_parts(e.code(), provider))?;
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
