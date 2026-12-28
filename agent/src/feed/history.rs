use super::{PAGE, Row};
use crate::{
    Host, claude,
    codex::goals::Goal,
    now,
    sessions::Store,
    turn::{Session, Turn},
};
use anyhow::{Context, Result};
use axum::{
    Json,
    response::{IntoResponse, Response},
};
use futures_util::future::{join_all, try_join_all};
use serde::Serialize;

#[derive(Serialize)]
struct Page<T> {
    items: Vec<T>,
    more: bool,
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
struct DirectoryEntry {
    key: String,
    title: String,
    project: String,
    configured_project: bool,
    updated: u64,
    unread: Option<String>,
}

#[derive(Serialize)]
pub struct Directory {
    items: Vec<DirectoryEntry>,
    incomplete: bool,
}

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
        self.feed.latest.sort_by_key(|_, id| self.feed.rows[id].seq);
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
        for (index, turn) in turns.into_iter().enumerate() {
            let local = turn
                .client_id
                .as_deref()
                .is_some_and(|s| s.starts_with("agent-"));
            let mut row = Row::from_turn(key, &session.cwd, turn);
            if !first || index > 0 {
                if first {
                    row.unload();
                }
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
                    if session.settings.model.is_some() {
                        self.set_model(key, &session.settings);
                    }
                    return;
                }
                row.id.clone_from(&prev.id);
                row.seq = prev.seq;
                row.completed = Some(now());
            }
            let mut thread = row.thread(local, &session, goal.clone());
            if !self.feed.viewers.contains_key(key) {
                thread.release_activity();
                row.unload();
            }
            self.threads.insert(key.clone(), thread);
            if let Some(previous) = self.feed.latest.insert(key.clone(), row.id.clone()) {
                self.feed.rows[&previous].unload();
            }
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
            let (turns, next, details) = claude::turns(&config.home, id, cursor, limit).await?;
            session.title = details.title;
            session.settings = details.settings;
            if !details.cwd.is_empty() {
                session.cwd = details.cwd;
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
                let limit = if self.store.lock().feed.latest.contains_key(&session.key) {
                    1
                } else {
                    3
                };
                let page = self.turns(&mut session, None, limit).await;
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
        }
        let mut store = self.store.lock();
        let problem = failed.then(|| "Some CLI history is unavailable.".into());
        if store.feed.failure != problem {
            store.feed.failure = problem;
            store.notify();
        }
    }

    pub async fn directory(&self, since: u64) -> Directory {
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
        let incomplete = lists.iter().any(Result::is_err);
        let mut sessions: HashMap<_, _> = lists
            .into_iter()
            .flatten()
            .flatten()
            .map(|s| (s.key.clone(), s))
            .collect();
        {
            let store = self.store.lock();
            for row in store.feed.recent() {
                let session = &store.threads[&row.key].session;
                if (row.created >= since || row.active() || session.unread.is_some())
                    && !sessions.contains_key(&row.key)
                {
                    sessions.insert(row.key.clone(), session.clone());
                }
            }
        }
        let items = sessions
            .into_values()
            .map(|s| {
                let (project, configured_project) = self.config.project_label(&s.cwd);
                DirectoryEntry {
                    key: s.key,
                    title: s.title,
                    project: project.into(),
                    configured_project,
                    updated: s.updated,
                    unread: s.unread,
                }
            })
            .collect();
        Directory { items, incomplete }
    }

    pub(super) async fn open_chat(&self, key: &str) -> Result<()> {
        let mut history = self.paging.lock().await;
        let cached = self.store.lock().threads.contains_key(key);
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
            anyhow::ensure!(store.threads.contains_key(key), "Conversation unavailable.");
        }
        drop(history);
        let unloaded = {
            let store = self.store.lock();
            store
                .feed
                .latest
                .get(key)
                .map(|id| &store.feed.rows[id])
                .filter(|row| row.body.is_none())
                .map(|row| (row.id.clone(), row.turn.clone()))
        };
        if let Some((id, turn)) = unloaded {
            let content = self.exchange(key, &turn).await?;
            let mut store = self.store.lock();
            if store.feed.latest.get(key) == Some(&id) {
                let row = &mut store.feed.rows[&id];
                if row.body.is_none() && row.turn == turn {
                    row.load(content);
                }
            }
        }
        Ok(())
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

    async fn exchanges(&self, key: &str, turns: &[&str]) -> Result<Vec<Turn>> {
        let (provider, session) = key.split_once(':').context("Missing provider.")?;
        if let Some(api) = self.codex.get(provider) {
            return try_join_all(turns.iter().map(|turn| api.exchange(session, turn))).await;
        }
        let config = self
            .config
            .providers
            .get(provider)
            .context("Provider unavailable.")?;
        claude::exchanges(&config.home, session, turns).await
    }

    async fn exchange(&self, key: &str, turn: &str) -> Result<Turn> {
        self.exchanges(key, &[turn])
            .await?
            .pop()
            .context("Missing turn.")
    }

    pub async fn progress(&self, id: &str) -> Result<Vec<String>> {
        let (key, turn) = {
            let store = self.store.lock();
            let row = store.feed.row(id)?;
            if row.active()
                && let Some(run) = store.threads.get(&row.key).and_then(|t| t.turn.as_ref())
                && run.id == row.turn
                && run.progress.len() >= run.saved_progress
            {
                return Ok(run.progress.clone());
            }
            (row.key.clone(), row.turn.clone())
        };
        Ok(self.exchange(&key, &turn).await?.progress)
    }

    pub fn message_response(&self, row: &Row) -> Result<Response> {
        let store = self.store.lock();
        let thread = store
            .threads
            .get(&row.key)
            .context("Conversation unavailable.")?;
        Ok(Json(row.view(&self.config, &thread.session, None, false, 0)).into_response())
    }

    pub async fn message(&self, id: &str) -> Result<Row> {
        let mut row = self.store.lock().feed.row(id)?.clone();
        if row.body.is_none() {
            row.load(self.exchange(&row.key, &row.turn).await?);
        }
        Ok(row)
    }

    pub async fn history(&self, before: &str, limit: Option<usize>) -> Result<Response> {
        let limit = limit.unwrap_or(PAGE).clamp(1, PAGE);
        let paging = self.paging.lock().await;
        let (mut rows, more, session) = loop {
            let (mut session, cursor) = {
                let mut store = self.store.lock();
                let feed = &store.feed;
                let key = &feed.row(before)?.key;
                let end = feed.rows.get_index_of(before).unwrap();
                let mut rows = feed.rows[..end]
                    .values()
                    .rev()
                    .filter(|row| &row.key == key)
                    .take(limit + 1)
                    .collect::<Vec<_>>();
                let cursor = feed.cursors.get(key);
                if rows.len() >= limit || cursor.is_none() {
                    let more = rows.len() > limit || cursor.is_some();
                    rows.truncate(limit);
                    let session = store.threads[key].session.clone();
                    let rows = rows.into_iter().rev().cloned().collect::<Vec<_>>();
                    for row in &rows {
                        store.feed.rows[&row.id].unload();
                    }
                    break (rows, more, session);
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
        let missing: Vec<_> = rows
            .iter()
            .filter(|r| r.body.is_none())
            .map(|r| r.turn.as_str())
            .collect();
        if !missing.is_empty() {
            let turns = self.exchanges(&rows[0].key, &missing).await?;
            for (row, turn) in rows.iter_mut().filter(|r| r.body.is_none()).zip(turns) {
                row.load(turn);
            }
        }
        let items = rows
            .iter()
            .map(|row| row.view(&self.config, &session, None, false, 0))
            .collect();
        Ok(Json(Page { items, more }).into_response())
    }
}
