use crate::{CommandError, Engine, codex::goals::Goal, turn::Session};
use anyhow::{Context, Result, ensure};
use tokio::time::{Duration, Instant, timeout_at};

#[derive(Default)]
pub(super) struct Target {
    pub session: Option<Session>,
    pub expected_goal: Option<Goal>,
    pub pending_request: Option<String>,
}

impl Target {
    pub fn key(&self) -> &str {
        self.session.as_ref().map_or("", |session| &session.key)
    }
}

impl Engine {
    pub(super) fn conversation(&self, session: Option<&str>, text: &str) -> Result<Target> {
        let store = self.store.lock();
        let key = if let Some(key) = session {
            key
        } else if let Some(row) = store.history.recent().next() {
            &row.key
        } else {
            return Ok(Target::default());
        };
        let thread = store
            .threads
            .get(key)
            .context("Conversation unavailable. Select it again before sending.")?;
        let session = Some(thread.session.clone());
        if text.split_whitespace().next() == Some("/goal") {
            return Ok(Target {
                session,
                expected_goal: thread.goal.clone(),
                pending_request: None,
            });
        }
        ensure!(!thread.needs_sync(), "Reconnecting. Try again shortly.");
        let pending_request = if thread.session.busy {
            ensure!(
                thread.owned(),
                "Wait for the other client to finish this request."
            );
            ensure!(
                key.starts_with("codex"),
                "Wait for the answer or stop this request first."
            );
            let request = store
                .history
                .latest
                .get(key)
                .context("Request unavailable.")?;
            Some(request.clone())
        } else {
            None
        };
        Ok(Target {
            session,
            expected_goal: None,
            pending_request,
        })
    }

    pub(super) async fn wait_for_turn(&self, key: &str, request: &str) -> Result<()> {
        let deadline = Instant::now() + Duration::from_secs(30);
        loop {
            let mut changes = {
                let store = self.store.lock();
                let thread = store
                    .threads
                    .get(key)
                    .context("Conversation unavailable.")?;
                let turn = thread.turn.as_ref().context("Request unavailable.")?;
                ensure!(!thread.needs_sync(), "Reconnecting. Try again shortly.");
                ensure!(
                    store
                        .history
                        .latest
                        .get(key)
                        .is_some_and(|id| id == request)
                        && turn.local
                        && !turn.stopped
                        && turn.error.is_empty(),
                    CommandError::TurnChanged
                );
                if !turn.busy || turn.can_stop() {
                    return Ok(());
                }
                store.subscribe()
            };
            timeout_at(deadline, changes.changed())
                .await
                .context(CommandError::Starting)??;
        }
    }
}
