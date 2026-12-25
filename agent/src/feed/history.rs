use super::{PAGE, Row};
use crate::{Host, claude, codex::goals::Goal, turn::Turn};
use anyhow::{Context, Result};
use futures_util::{
    future::join_all,
    stream::{self, StreamExt},
};
use serde_json::{Value, json};

impl Host {
    async fn turns(
        &self,
        key: &str,
        cursor: Option<&str>,
    ) -> Result<(Vec<Turn>, Option<String>, Option<Goal>)> {
        let (provider, id) = key.split_once(':').context("Missing provider.")?;
        if let Some(api) = self.codex.get(provider) {
            let (turns, next) = api.turns(id, cursor, PAGE + 1).await?;
            let goal = if cursor.is_none() && !turns.is_empty() {
                api.goal(id).await.unwrap_or_default()
            } else {
                None
            };
            Ok((turns, next, goal))
        } else {
            let config = self
                .config
                .providers
                .get(provider)
                .context("Provider unavailable.")?;
            let (turns, next) = claude::turns(&config.home, id, cursor, PAGE + 1).await?;
            Ok((turns, next, None))
        }
    }

    async fn fetch(&self, before: Option<&str>) -> Result<()> {
        let _guard = self.paging.lock().await;
        loop {
            let sources = {
                let store = self.store.lock();
                let feed = &store.feed;
                let end = match before {
                    Some(id) => feed.rows.get_index_of(id).context("Message unavailable.")?,
                    None => feed.rows.len(),
                };
                let cutoff = feed.rows[..end]
                    .values()
                    .rev()
                    .nth(PAGE)
                    .map_or(0, |r| r.created);
                feed.cursors
                    .iter()
                    .filter(|(_, (start, _))| *start > cutoff)
                    .map(|(key, (_, cursor))| (key.clone(), cursor.clone()))
                    .collect::<Vec<_>>()
            };
            if sources.is_empty() {
                break;
            }
            let pages = stream::iter(sources)
                .map(|(key, cursor)| async move {
                    let page = self.turns(&key, cursor.as_deref()).await;
                    (key, page)
                })
                .buffer_unordered(4)
                .collect::<Vec<_>>()
                .await;
            let mut store = self.store.lock();
            let mut failed = false;
            for (key, page) in pages {
                let Ok((turns, next, goal)) = page else {
                    failed = true;
                    continue;
                };
                let feed = &mut store.feed;
                let cwd = &feed.folders[&key];
                if let Some(next) = next.filter(|s| !s.is_empty())
                    && let Some(oldest) = turns.last()
                {
                    feed.cursors
                        .insert(key.clone(), (oldest.created, Some(next)));
                } else {
                    feed.cursors.remove(&key);
                }
                let mut restore = None;
                for turn in turns {
                    let mut row = Row::from_turn(&key, cwd, turn);
                    if !feed.latest.contains_key(&key) {
                        row.goal = goal.clone();
                        restore = Some(row.thread());
                        feed.latest.insert(key.clone(), row.id.clone());
                    }
                    feed.rows.entry(row.id.clone()).or_insert(row);
                }
                if let Some(thread) = restore {
                    store.threads.insert(key, thread);
                }
            }
            store
                .feed
                .rows
                .sort_by(|a, r, b, s| r.seq.cmp(&s.seq).then_with(|| a.cmp(b)));
            let mut previous = 0;
            for row in store.feed.rows.values_mut() {
                row.seq = row.seq.max(previous + 1);
                previous = row.seq;
            }
            if before.is_none() {
                store.feed.trim();
            }
            store.feed.failure = failed.then(|| "Some CLI history is unavailable.".into());
            if failed {
                break;
            }
        }
        Ok(())
    }

    pub async fn recent(&self) {
        let _ = self.fetch(None).await;
    }

    pub async fn reference(&self, id: &str) -> Result<Row> {
        let source = {
            let store = self.store.lock();
            let feed = &store.feed;
            if feed.rows.contains_key(id) {
                None
            } else {
                let child = feed
                    .rows
                    .values()
                    .find(|r| r.parent == id)
                    .context("Original message unavailable.")?;
                let (_, cursor) = feed
                    .cursors
                    .get(&child.key)
                    .context("Original message unavailable.")?;
                Some((child.key.clone(), child.cwd.clone(), cursor.clone()))
            }
        };
        let Some((key, cwd, mut cursor)) = source else {
            return self.message(id).await;
        };
        while let Some(before) = cursor {
            let (turns, next, _) = self.turns(&key, Some(&before)).await?;
            for turn in turns {
                let row = Row::from_turn(&key, &cwd, turn);
                if row.id == id {
                    return Ok(row);
                }
            }
            cursor = next.filter(|s| !s.is_empty());
        }
        anyhow::bail!("Original message unavailable.")
    }

    pub async fn message(&self, id: &str) -> Result<Row> {
        let mut row = self.store.lock().feed.row(id)?.clone();
        if row.unloaded {
            let (provider, session) = row.key.split_once(':').context("Missing provider.")?;
            let turn = if let Some(api) = self.codex.get(provider) {
                api.exchange(session, &row.turn).await?
            } else {
                let config = self
                    .config
                    .providers
                    .get(provider)
                    .context("Provider unavailable.")?;
                claude::exchange(&config.home, session, &row.turn).await?
            };
            row.content(turn);
        }
        Ok(row)
    }

    pub async fn history(&self, before: &str) -> Result<Value> {
        self.fetch(Some(before)).await?;
        let (ids, more) = {
            let store = self.store.lock();
            let rows = &store.feed.rows;
            let end = rows.get_index_of(before).context("Message unavailable.")?;
            let start = end.saturating_sub(PAGE);
            (
                rows[start..end].keys().cloned().collect::<Vec<_>>(),
                start > 0,
            )
        };
        let loaded = join_all(ids.iter().map(|id| self.message(id))).await;
        let mut store = self.store.lock();
        let items = loaded
            .into_iter()
            .map(|row| Ok(store.view(&row?, 0)))
            .collect::<Result<Vec<_>>>()?;
        store.feed.trim();
        Ok(json!({"items":items,"more":more}))
    }
}
