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

impl History {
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
    fn sort_rows(&mut self) {
        self.feed
            .rows
            .sort_by(|a, r, b, s| r.seq.cmp(&s.seq).then_with(|| a.cmp(b)));
        let mut previous = 0;
        for row in self.feed.rows.values_mut() {
            row.seq = row.seq.max(previous + 1);
            previous = row.seq;
        }
    }

    fn import(
        &mut self,
        session: Session,
        turns: Vec<Turn>,
        next: Option<String>,
        goal: Option<Goal>,
        first: bool,
    ) {
        let key = &session.key;
        if first && self.threads.get(key).is_some_and(|t| t.owned()) {
            return;
        }
        let cursor = next.filter(|s| !s.is_empty());
        for turn in turns {
            let local = turn
                .client_id
                .as_deref()
                .is_some_and(|s| s.starts_with("agent-"));
            let mut row = Row::from_turn(key, &session.cwd, turn);
            if !first {
                if !self
                    .feed
                    .rows
                    .values()
                    .any(|r| r.key == *key && r.turn == row.turn)
                {
                    self.feed.rows.insert(row.id.clone(), row);
                }
                continue;
            }
            if let Some(prev) = self.feed.latest.get(key).map(|id| &self.feed.rows[id])
                && prev.turn == row.turn
            {
                if !prev.active() || row.active() {
                    return;
                }
                row.id.clone_from(&prev.id);
                row.seq = prev.seq;
            }
            row.goal = goal.clone();
            let title = if session.title.is_empty() {
                crate::turn::title(&row.text)
            } else {
                session.title.clone()
            };
            self.threads.insert(
                key.clone(),
                row.thread(local, title, session.unread.clone()),
            );
            self.feed.latest.insert(key.clone(), row.id.clone());
            row.revision = self.notify();
            row.answered = row.revision;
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
            return api.sessions(cursor, PAGE + 1, None, None).await;
        }
        let config = &self.config.providers[name];
        Ok((claude::sessions(name, &config.home).await?, None))
    }

    async fn turns(
        &self,
        session: &mut Session,
        cursor: Option<&str>,
        limit: usize,
    ) -> Result<(Vec<Turn>, Option<String>, Option<Goal>)> {
        let (provider, id) = session.key.split_once(':').context("Missing provider.")?;
        if let Some(api) = self.codex.get(provider) {
            let (turns, next) = api.turns(id, cursor, limit).await?;
            let goal = if cursor.is_none() && !turns.is_empty() {
                api.goal(id).await.unwrap_or_default()
            } else {
                None
            };
            Ok((turns, next, goal))
        } else {
            let config = &self.config.providers[provider];
            let (turns, next, cwd, title) = claude::turns(&config.home, id, cursor, limit).await?;
            session.title = title;
            if !cwd.is_empty() {
                session.cwd = cwd;
            }
            Ok((turns, next, None))
        }
    }

    pub async fn recent(&self) {
        let mut history = self.paging.lock().await;
        let checked = now();
        let mut failed = false;
        if history.dirty.is_empty() && checked.saturating_sub(history.checked) < 2000 {
            return;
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
                Ok((sessions, next)) => {
                    let mut store = self.store.lock();
                    for session in &sessions {
                        store.set_unread(&session.key, session.unread.clone());
                    }
                    drop(store);
                    history.discover(name, true, sessions, next);
                }
                Err(_) => failed = true,
            }
        }
        history.checked = checked;
        loop {
            let cutoff = self
                .store
                .lock()
                .feed
                .recent()
                .nth(PAGE - 1)
                .map_or(0, |r| r.created);
            let mut sources = history
                .pending
                .values()
                .filter(|s| s.updated >= cutoff)
                .cloned()
                .collect::<Vec<_>>();
            sources.sort_unstable_by_key(|s| std::cmp::Reverse(s.updated));
            let bound = sources.first().map_or(cutoff, |s| s.updated);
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
            let pages = join_all(sources.into_iter().take(4).map(|mut session| async move {
                let page = self.turns(&mut session, None, 1).await;
                (session, page)
            }))
            .await;
            let mut store = self.store.lock();
            for (session, page) in pages {
                history.pending.remove(&session.key);
                match page {
                    Ok((turns, next, goal)) => store.import(session, turns, next, goal, true),
                    Err(_) => {
                        failed = true;
                        history.seen.remove(&session.key);
                    }
                }
            }
            store.sort_rows();
            store.feed.trim();
        }
        let mut store = self.store.lock();
        let problem = failed.then(|| "Some CLI history is unavailable.".into());
        if store.feed.failure != problem {
            store.feed.failure = problem;
            store.notify();
        }
    }

    pub async fn directory(&self, since: u64) -> Value {
        let lists = join_all(
            self.config
                .providers
                .iter()
                .map(|(name, config)| async move {
                    if let Some(api) = self.codex.get(name) {
                        api.directory(None, since).await
                    } else {
                        let mut catalog = self.pin_sync.lock().await;
                        claude::directory(name, &config.home, &mut catalog, since).await
                    }
                }),
        )
        .await;
        let mut data = json!({"incomplete":lists.iter().any(Result::is_err)});
        data["items"] = Value::Array(lists.into_iter().flatten().flatten().map(|s| {
            let (project, configured) = self.config.project_label(&s.cwd);
            json!({"key":s.key, "title":s.title, "project":project, "configuredProject":configured, "updated":s.updated, "unread":s.unread})
        }).collect());
        data
    }

    pub async fn chat(&self, key: &str) -> Result<Value> {
        let mut history = self.paging.lock().await;
        let cached = self.store.lock().feed.latest.contains_key(key);
        if !cached || history.pending.contains_key(key) {
            let known = history
                .pending
                .get(key)
                .cloned()
                .or_else(|| self.store.lock().pins.get(key).cloned());
            let mut session = if let Some(session) = known {
                session
            } else {
                let (provider, id) = key.split_once(':').context("Missing provider.")?;
                if let Some(api) = self.codex.get(provider) {
                    api.session(id).await?
                } else {
                    anyhow::ensure!(
                        self.config.providers.contains_key(provider),
                        "Provider unavailable."
                    );
                    Session {
                        key: key.into(),
                        ..Default::default()
                    }
                }
            };
            let (turns, next, goal) = self.turns(&mut session, None, 1).await?;
            let mut store = self.store.lock();
            store.import(session, turns, next, goal, true);
            store.sort_rows();
            history.pending.remove(key);
        }
        drop(history);
        let id = self
            .store
            .lock()
            .feed
            .latest
            .get(key)
            .cloned()
            .context("Conversation unavailable.")?;
        let row = self.message(&id).await?;
        let mut store = self.store.lock();
        let data = store.view(&row, 0, &self.config);
        store.feed.trim();
        Ok(data)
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
                let cursor = feed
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
            let (turns, next, _) = self.turns(&mut session, Some(&before), PAGE).await?;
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

    async fn exchange(&self, key: &str, turn: &str) -> Result<Turn> {
        let (provider, session) = key.split_once(':').context("Missing provider.")?;
        if let Some(api) = self.codex.get(provider) {
            return api.exchange(session, turn).await;
        }
        let config = self
            .config
            .providers
            .get(provider)
            .context("Provider unavailable.")?;
        claude::exchange(&config.home, session, turn).await
    }

    pub async fn progress(&self, id: &str) -> Result<Vec<String>> {
        let (key, turn) = {
            let store = self.store.lock();
            let row = store.feed.row(id)?;
            if row.active()
                && let Some(run) = store.threads.get(&row.key).and_then(|t| t.turn.as_ref())
                && run.id == row.turn
            {
                return Ok(run.progress.clone());
            }
            (row.key.clone(), row.turn.clone())
        };
        Ok(self.exchange(&key, &turn).await?.progress)
    }

    pub async fn message(&self, id: &str) -> Result<Row> {
        let mut row = self.store.lock().feed.row(id)?.clone();
        if row.unloaded {
            row.content(self.exchange(&row.key, &row.turn).await?);
        }
        Ok(row)
    }

    pub async fn history(&self, before: &str, limit: Option<usize>) -> Result<Value> {
        let limit = limit.unwrap_or(PAGE).clamp(1, PAGE);
        let paging = self.paging.lock().await;
        let (ids, more) = loop {
            let (mut session, cursor) = {
                let store = self.store.lock();
                let feed = &store.feed;
                let key = &feed.row(before)?.key;
                let end = feed.rows.get_index_of(before).unwrap();
                let mut ids = feed.rows[..end]
                    .values()
                    .rev()
                    .filter(|row| &row.key == key)
                    .take(limit + 1)
                    .map(|row| row.id.clone())
                    .collect::<Vec<_>>();
                let cursor = feed.cursors.get(key);
                if ids.len() >= limit || cursor.is_none() {
                    let more = ids.len() > limit || cursor.is_some();
                    ids.truncate(limit);
                    ids.reverse();
                    break (ids, more);
                }
                (store.threads[key].session.clone(), cursor.cloned())
            };
            let (turns, next, _) = self.turns(&mut session, cursor.as_deref(), limit).await?;
            anyhow::ensure!(next != cursor, "Earlier messages unavailable.");
            let mut store = self.store.lock();
            store.import(session, turns, next, None, false);
            store.sort_rows();
        };
        drop(paging);
        let loaded = join_all(ids.iter().map(|id| self.message(id))).await;
        let mut store = self.store.lock();
        let items = loaded
            .into_iter()
            .map(|row| Ok(store.view(&row?, 0, &self.config)))
            .collect::<Result<Vec<_>>>()?;
        store.feed.trim();
        let mut data = json!({"more":more});
        data["items"] = Value::Array(items);
        Ok(data)
    }
}
