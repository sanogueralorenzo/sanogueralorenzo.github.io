use crate::{
    Host,
    codex::goals::Goal,
    server::{Action, Input},
    turn::Session,
};
use anyhow::{Context, Result, ensure};
use tokio::time::{Duration, Instant, timeout_at};

#[derive(Default)]
pub(super) struct Target {
    pub session: Option<Session>,
    pub expected_goal: Option<Goal>,
    pub follow_up: Option<FollowUp>,
}

pub(super) enum FollowUp {
    Request(String),
    Turn(String),
}

impl Target {
    pub fn key(&self) -> &str {
        self.session.as_ref().map_or("", |session| &session.key)
    }
}

impl Host {
    pub(super) fn conversation(&self, input: &Input) -> Result<Target> {
        let store = self.store.lock();
        let key = if input.action == Action::Queue {
            &input.key
        } else if let Some(key) = &input.session {
            key
        } else if !input.key.is_empty() {
            &store.feed.row(&input.key)?.key
        } else if let Some(row) = store.feed.recent().next() {
            &row.key
        } else {
            return Ok(Target::default());
        };
        let thread = store
            .threads
            .get(key)
            .context("Conversation unavailable. Select it again before sending.")?;
        let session = Some(thread.session.clone());
        if input.action == Action::Queue {
            let turn = input.turn.clone().context("Reply to an active request.")?;
            return Ok(Target {
                session,
                expected_goal: input.expected_goal.clone(),
                follow_up: Some(FollowUp::Turn(turn)),
            });
        }
        if input.text.split_whitespace().next() == Some("/goal") {
            return Ok(Target {
                session,
                expected_goal: thread.goal.clone(),
                follow_up: None,
            });
        }
        ensure!(!thread.needs_sync(), "Reconnecting. Try again shortly.");
        let follow_up = if thread.session.busy {
            ensure!(
                thread.owned(),
                "Wait for the other client to finish this request."
            );
            ensure!(
                key.starts_with("codex"),
                "Wait for the answer or stop this request first."
            );
            let request = store.feed.latest.get(key).context("Request unavailable.")?;
            Some(FollowUp::Request(request.clone()))
        } else {
            None
        };
        Ok(Target {
            session,
            expected_goal: None,
            follow_up,
        })
    }

    pub(super) async fn wait_for_turn(&self, key: &str, follow_up: &FollowUp) -> Result<()> {
        let deadline = Instant::now() + Duration::from_secs(30);
        loop {
            let mut changes = {
                let store = self.store.lock();
                let thread = store
                    .threads
                    .get(key)
                    .context("Conversation unavailable.")?;
                let turn = thread.turn.as_ref().context("Request unavailable.")?;
                match follow_up {
                    FollowUp::Turn(id) => {
                        ensure!(
                            turn.can_stop() && turn.id == *id,
                            "That turn ended. Review your draft before sending a new message."
                        );
                        return Ok(());
                    }
                    FollowUp::Request(id) => {
                        ensure!(!thread.needs_sync(), "Reconnecting. Try again shortly.");
                        ensure!(
                            store.feed.latest.get(key) == Some(id)
                                && turn.local
                                && !turn.stopped
                                && turn.error.is_empty(),
                            "The turn changed or stopped. Review your draft before sending."
                        );
                    }
                }
                if !turn.busy || turn.can_stop() {
                    return Ok(());
                }
                store.subscribe()
            };
            timeout_at(deadline, changes.changed())
                .await
                .context("This turn is still starting. Your draft is saved.")??;
        }
    }
}
