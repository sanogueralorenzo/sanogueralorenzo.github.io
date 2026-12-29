use super::{PAGE, Row, timeline::Card};
use crate::{
    Host, claude,
    turn::{Session, Thread},
};
use anyhow::{Context, Result, ensure};
use axum::{
    Json,
    response::{IntoResponse, Response},
};
use futures_util::{StreamExt, stream};
use serde::{Deserialize, Serialize};
use std::collections::{BTreeMap, HashSet, VecDeque};

#[derive(Default, Deserialize, Serialize)]
struct Position {
    cursor: Option<String>,
    after: Option<(u64, String)>,
}

struct Source<'a> {
    name: &'a str,
    position: Position,
    rows: VecDeque<Session>,
    next: Option<String>,
}

impl Source<'_> {
    async fn fill(&mut self, host: &Host) -> Result<()> {
        loop {
            let cursor = self.position.cursor.as_deref();
            let (mut rows, next) = host.list(self.name, cursor).await?;
            if !host.codex.contains_key(self.name) {
                rows.sort_unstable_by(|a, b| (b.updated, &b.key).cmp(&(a.updated, &a.key)));
            }
            let skip = self.position.after.as_ref().map_or(0, |(time, key)| {
                rows.iter().position(|s| s.key == *key).map_or_else(
                    || rows.partition_point(|s| s.updated >= *time),
                    |index| index + 1,
                )
            });
            self.rows = rows.into_iter().skip(skip).collect();
            self.next = next.filter(|s| !s.is_empty());
            ensure!(
                self.next.is_none() || self.next != self.position.cursor,
                "Could not load older chats."
            );
            if !self.rows.is_empty() || self.next.is_none() {
                return Ok(());
            }
            self.advance();
        }
    }

    fn advance(&mut self) {
        self.position = Position {
            cursor: self.next.take(),
            after: None,
        };
    }
}

#[derive(Serialize)]
struct Page<'a> {
    items: Vec<Card<'a>>,
    next: Option<String>,
}

impl Host {
    async fn summary(&self, mut session: Session) -> Result<Option<(Row, Thread)>> {
        let (provider, id) = session.key.split_once(':').context("Missing provider.")?;
        let turn = if let Some(api) = self.codex.get(provider) {
            if session.updated == 0 {
                let (metadata, turn) = tokio::try_join!(api.session(id), api.read(id))?;
                session = metadata;
                turn
            } else {
                api.read(id).await?
            }
        } else {
            let config = self
                .config
                .providers
                .get(provider)
                .context("Provider unavailable.")?;
            let (mut turns, _, details) = claude::turns(&config.home, id, None, 1).await?;
            session.title = details.title;
            session.cwd = details.cwd;
            turns.pop()
        };
        Ok(turn.map(|turn| {
            let mut row = Row::from_turn(&session.key, &session.cwd, turn);
            let thread = row.thread(false, &session, None);
            row.unload();
            (row, thread)
        }))
    }

    async fn older_sessions(&self, before: &str) -> Result<(Vec<Session>, Option<String>)> {
        let mut sessions = Vec::with_capacity(PAGE);
        let mut sources = Vec::new();
        let mut positions: BTreeMap<String, Position> = if before.is_empty() {
            BTreeMap::new()
        } else {
            serde_json::from_str(before)?
        };
        for name in self.config.providers.keys() {
            let position = positions.remove(name);
            if !before.is_empty() && position.is_none() {
                continue;
            }
            sources.push(Source {
                name,
                position: position.unwrap_or_default(),
                rows: VecDeque::new(),
                next: None,
            });
        }
        futures_util::future::try_join_all(sources.iter_mut().map(|s| s.fill(self))).await?;
        let mut seen: HashSet<_> = self
            .store
            .lock()
            .feed
            .timeline()
            .into_iter()
            .map(|r| r.key.clone())
            .collect();
        while sessions.len() < PAGE {
            let Some(source) = sources
                .iter_mut()
                .filter(|s| !s.rows.is_empty())
                .max_by_key(|s| s.rows[0].updated)
            else {
                break;
            };
            let session = source.rows.pop_front().unwrap();
            source.position.after = Some((session.updated, session.key.clone()));
            if seen.insert(session.key.clone()) {
                sessions.push(session);
            }
            if source.rows.is_empty() && source.next.is_some() && sessions.len() < PAGE {
                source.advance();
                source.fill(self).await?;
            }
        }
        let more: BTreeMap<_, _> = sources
            .into_iter()
            .filter(|s| !s.rows.is_empty() || s.next.is_some())
            .map(|mut s| {
                if s.rows.is_empty() {
                    s.advance();
                }
                (s.name, s.position)
            })
            .collect();
        let next = (!more.is_empty())
            .then(|| serde_json::to_string(&more))
            .transpose()?;
        Ok((sessions, next))
    }

    pub async fn older(&self, before: &str, keys: &[String]) -> Result<Response> {
        ensure!(keys.len() <= PAGE, "Too many sessions.");
        let (sessions, next) = if keys.is_empty() {
            self.older_sessions(before).await?
        } else {
            let sessions = keys
                .iter()
                .map(|key| Session {
                    key: key.clone(),
                    ..Default::default()
                })
                .collect();
            (sessions, None)
        };
        let rows = stream::iter(sessions)
            .map(|session| self.summary(session))
            .buffered(4)
            .collect::<Vec<_>>()
            .await;
        if !rows.is_empty() && rows.iter().all(Result::is_err) {
            anyhow::bail!("Could not load older chats.");
        }
        let items = rows
            .iter()
            .filter_map(|row| row.as_ref().ok()?.as_ref())
            .map(|(row, thread)| Card::new(&self.config, row, thread))
            .collect();
        Ok(Json(Page { items, next }).into_response())
    }
}
