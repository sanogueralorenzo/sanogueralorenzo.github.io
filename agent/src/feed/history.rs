use super::{PAGE, Row};
use crate::{
    Host, claude,
    codex::goals::Goal,
    now,
    sessions::Store,
    turn::{Session, Turn},
};
use anyhow::{Context, Result};
use futures_util::future::join_all;
use serde_json::{Value, json};
use std::collections::{HashMap, HashSet};

#[derive(Default)]
pub struct History {
    checked: u64,
    pub(super) dirty: HashSet<String>,
    pub(super) seen: HashMap<String, u64>,
    pending: HashMap<String, Session>,
    more: HashMap<String, (u64, String)>,
}

struct Source {
    session: Session,
    cursor: Option<String>,
}

impl History {
    fn sources(&self, store: &Store, before: Option<&str>) -> Result<(u64, Vec<Source>)> {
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
        let mut sources = self
            .pending
            .values()
            .filter(|s| s.updated >= cutoff)
            .map(|s| Source {
                session: s.clone(),
                cursor: None,
            })
            .collect::<Vec<_>>();
        for (key, (time, cursor)) in &feed.cursors {
            if *time >= cutoff && !self.pending.contains_key(key) {
                let mut session = store.threads[key].session.clone();
                session.updated = *time;
                sources.push(Source {
                    session,
                    cursor: Some(cursor.clone()),
                });
            }
        }
        sources.sort_unstable_by_key(|s| std::cmp::Reverse(s.session.updated));
        Ok((cutoff, sources))
    }

    fn discover(
        &mut self,
        provider: &str,
        first: bool,
        sessions: Vec<Session>,
        next: Option<String>,
    ) {
        let overlap = sessions.iter().any(|s| self.seen.contains_key(&s.key));
        if !first || !overlap {
            if let Some(next) = next.filter(|c| !c.is_empty()) {
                let until = sessions.last().map_or(u64::MAX, |s| s.updated);
                self.more.insert(provider.to_owned(), (until, next));
            } else {
                self.more.remove(provider);
            }
        }
        for session in sessions {
            if self.seen.insert(session.key.clone(), session.updated) != Some(session.updated)
                || session.updated >= self.checked
            {
                self.pending.insert(session.key.clone(), session);
            }
        }
    }
}

impl Store {
    fn import(
        &mut self,
        session: Session,
        turns: Vec<Turn>,
        next: Option<String>,
        goal: Option<Goal>,
        first: bool,
        recent: bool,
    ) {
        let key = &session.key;
        if first && self.threads.get(key).is_some_and(|t| t.owned()) {
            return;
        }
        let previous = self.feed.latest.get(key).cloned();
        let mut head = first;
        let cursor = next
            .filter(|s| !s.is_empty())
            .zip(turns.last())
            .map(|(n, t)| (t.created, n));
        for turn in turns {
            let local = turn
                .client_id
                .as_deref()
                .is_some_and(|s| s.starts_with("agent-"));
            let mut row = Row::from_turn(key, &session.cwd, turn);
            if first
                && let Some(prev) = previous.as_ref().map(|id| &self.feed.rows[id])
                && prev.turn == row.turn
            {
                if !head || !prev.active() || row.active() {
                    return;
                }
                row.id.clone_from(&prev.id);
                row.seq = prev.seq;
            }
            if self.feed.rows.contains_key(&row.id) && !head {
                if first {
                    return;
                }
                continue;
            }
            if head {
                row.goal = goal.clone();
                self.threads.insert(
                    key.clone(),
                    row.thread(
                        local,
                        if session.title.is_empty() {
                            crate::turn::title(&row.text)
                        } else {
                            session.title.clone()
                        },
                    ),
                );
                self.feed.latest.insert(key.clone(), row.id.clone());
                head = false;
            }
            if first && recent {
                row.revision = self.notify();
                row.answered = row.revision;
            }
            self.feed.rows.insert(row.id.clone(), row);
        }
        if let Some(cursor) = cursor {
            self.feed.cursors.insert(key.clone(), cursor);
        } else {
            self.feed.cursors.remove(key);
        }
    }
}

impl Host {
    async fn list(
        &self,
        name: &str,
        cursor: Option<&str>,
    ) -> Result<(Vec<Session>, Option<String>)> {
        if let Some(api) = self.codex.get(name) {
            return api.sessions(cursor, PAGE + 1, None).await;
        }
        let config = &self.config.providers[name];
        Ok((claude::sessions(name, &config.home).await?, None))
    }

    async fn turns(
        &self,
        session: &mut Session,
        cursor: Option<&str>,
    ) -> Result<(Vec<Turn>, Option<String>, Option<Goal>)> {
        let (provider, id) = session.key.split_once(':').context("Missing provider.")?;
        if let Some(api) = self.codex.get(provider) {
            let (turns, next) = api.turns(id, cursor, PAGE + 1).await?;
            let goal = if cursor.is_none() && !turns.is_empty() {
                api.goal(id).await.unwrap_or_default()
            } else {
                None
            };
            Ok((turns, next, goal))
        } else {
            let config = &self.config.providers[provider];
            let (turns, next, cwd, title) =
                claude::turns(&config.home, id, cursor, PAGE + 1).await?;
            session.title = title;
            if !cwd.is_empty() {
                session.cwd = cwd;
            }
            Ok((turns, next, None))
        }
    }

    async fn fetch(&self, before: Option<&str>) -> Result<()> {
        let mut history = self.paging.lock().await;
        let checked = now();
        let mut failed = false;
        if before.is_none() {
            if history.dirty.is_empty() && checked.saturating_sub(history.checked) < 2000 {
                return Ok(());
            }
            let changed = std::mem::take(&mut history.dirty);
            let lists = join_all(
                self.config
                    .providers
                    .keys()
                    .filter(|name| changed.is_empty() || changed.contains(*name))
                    .map(|name| async move { (name, self.list(name, None).await) }),
            )
            .await;
            for (name, page) in lists {
                match page {
                    Ok((sessions, next)) => history.discover(name, true, sessions, next),
                    Err(_) => failed = true,
                }
            }
            history.checked = checked;
        }
        loop {
            let (cutoff, sources) = history.sources(&self.store.lock(), before)?;
            let bound = sources.first().map_or(cutoff, |s| s.session.updated);
            if let Some((provider, (_, cursor))) = history
                .more
                .iter()
                .find(|(_, (time, _))| *time > bound)
                .map(|(k, v)| (k.clone(), v.clone()))
            {
                match self.list(&provider, Some(&cursor)).await {
                    Ok((sessions, next)) => history.discover(&provider, false, sessions, next),
                    Err(_) => {
                        failed = true;
                        break;
                    }
                }
                continue;
            }
            if sources.is_empty() {
                break;
            }
            let pages = join_all(sources.into_iter().take(4).map(
                |Source {
                     mut session,
                     cursor,
                 }| async move {
                    let page = self.turns(&mut session, cursor.as_deref()).await;
                    (session, cursor.is_none(), page)
                },
            ))
            .await;
            let mut store = self.store.lock();
            for (session, first, page) in pages {
                history.pending.remove(&session.key);
                match page {
                    Ok((turns, next, goal)) => {
                        store.import(session, turns, next, goal, first, before.is_none())
                    }
                    Err(_) => {
                        failed = true;
                        history.seen.remove(&session.key);
                        store.feed.cursors.remove(&session.key);
                    }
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
        }
        let mut store = self.store.lock();
        let problem = failed.then(|| "Some CLI history is unavailable.".into());
        if store.feed.failure != problem {
            store.feed.failure = problem;
            store.notify();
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
                Some((
                    store.threads[&child.key].session.clone(),
                    Some(cursor.clone()),
                ))
            }
        };
        let Some((mut session, mut cursor)) = source else {
            return self.message(id).await;
        };
        while let Some(before) = cursor {
            let (turns, next, _) = self.turns(&mut session, Some(&before)).await?;
            for turn in turns {
                let row = Row::from_turn(&session.key, &session.cwd, turn);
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
            .map(|row| Ok(store.view(&row?, 0, &self.config)))
            .collect::<Result<Vec<_>>>()?;
        store.feed.trim();
        Ok(json!({"items":items,"more":more}))
    }
}
