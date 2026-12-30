use super::{PAGE, Row, timeline::Card};
use crate::{
    Host,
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
    async fn fill(&mut self, host: &Host, exclude: usize) -> Result<()> {
        if !host.codex.contains_key(self.name) {
            let home = &host.config.providers[self.name].home;
            self.rows = host
                .pin_sync
                .lock()
                .await
                .page(
                    self.name,
                    home,
                    self.position.after.as_ref(),
                    PAGE + exclude + 1,
                )
                .await?
                .into();
            return Ok(());
        }
        loop {
            let (rows, next) = host
                .list(self.name, self.position.cursor.as_deref())
                .await?;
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

enum Summary {
    Title(Session),
    Preview(Box<(Row, Thread)>),
}

impl Host {
    async fn summary(&self, session: Session) -> Result<Option<Summary>> {
        let (provider, id) = session.key.split_once(':').context("Missing provider.")?;
        let Some(api) = self.codex.get(provider) else {
            let metadata = if session.updated == 0 {
                self.pin_sync.lock().await.session(provider, &session.key)
            } else {
                Some(session)
            };
            return Ok(metadata.map(Summary::Title));
        };
        let metadata = if session.updated == 0 {
            Some(api.session(id).await?)
        } else {
            None
        };
        let details = metadata.as_ref().unwrap_or(&session);
        if !details.busy && details.unread.is_none() && !details.title.is_empty() {
            return Ok(Some(Summary::Title(metadata.unwrap_or(session))));
        }
        Ok(api.read(id).await?.map(|turn| {
            let mut row = Row::from_turn(&details.key, &details.cwd, turn);
            let thread = row.thread(false, details, None);
            row.unload();
            Summary::Preview(Box::new((row, thread)))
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
        let mut seen: HashSet<_> = self
            .store
            .lock()
            .feed
            .timeline()
            .into_iter()
            .map(|r| r.key.clone())
            .collect();
        futures_util::future::try_join_all(sources.iter_mut().map(|s| s.fill(self, seen.len())))
            .await?;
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
                source.fill(self, seen.len()).await?;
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
            .map(|summary| match summary {
                Summary::Title(session) => Card::title(&self.config, session),
                Summary::Preview(pair) => Card::new(&self.config, &pair.0, &pair.1),
            })
            .collect();
        Ok(Json(Page { items, next }).into_response())
    }
}
