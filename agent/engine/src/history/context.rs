use super::Exchange;
use crate::{Engine, Turn, claude};
use anyhow::{Context, Result, ensure};

#[derive(serde::Serialize)]
pub struct ContextTurn {
    pub user: String,
    pub assistant: String,
}

impl Engine {
    pub async fn recent_context(&self, row: &Exchange, limit: usize) -> Result<Vec<ContextTurn>> {
        let (provider, id) = row.key.split_once(':').context("Missing provider.")?;
        let turns = if let Some(api) = self.codex.get(provider) {
            api.turns(id, None, limit).await?.0
        } else {
            let config = self
                .config
                .providers
                .get(provider)
                .context("Missing provider.")?;
            claude::turns(&config.home, id, None, limit).await?.0
        };
        let complete =
            |t: &Turn| !t.busy && !t.stopped && t.error.is_empty() && !t.answer.is_empty();
        ensure!(
            turns
                .first()
                .is_some_and(|t| t.id == row.turn && complete(t)),
            "Turn changed."
        );
        Ok(turns
            .into_iter()
            .rev()
            .filter(complete)
            .map(|turn| {
                let user = std::iter::once(&turn.question)
                    .chain(&turn.steers)
                    .map(|s| {
                        s.split_once("\nShared file: ")
                            .map_or(s.as_str(), |(text, _)| text)
                    })
                    .collect::<Vec<_>>()
                    .join("\n");
                ContextTurn {
                    user,
                    assistant: turn.answer,
                }
            })
            .collect())
    }
}
