use super::{Exchange, PAGE};
use crate::{
    Engine, claude,
    codex::goals::Goal,
    now,
    sessions::Store,
    turn::{Session, Turn},
};
use anyhow::{Context, Result};
use futures_util::future::join_all;
use indexmap::IndexMap;
use std::collections::{HashMap, HashSet};

#[derive(Default)]
pub struct History {
    checked: u64,
    pub(super) dirty: HashSet<String>,
    pub(super) seen: HashMap<String, u64>,
    pub(super) pending: IndexMap<String, Session>,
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
        let mut changed = false;
        for session in sessions {
            if self.seen.insert(session.key.clone(), session.updated) != Some(session.updated)
                || session.updated >= self.checked
            {
                self.pending.insert(session.key.clone(), session);
                changed = true;
            }
        }
        if changed {
            self.pending.sort_unstable_by_key(|_, s| s.updated);
        }
    }
}

impl Store {
    fn sort_rows(&mut self) {
        self.history
            .rows
            .sort_by(|a, r, b, s| r.seq.cmp(&s.seq).then_with(|| a.cmp(b)));
        let mut previous = 0;
        for row in self.history.rows.values_mut() {
            row.seq = row.seq.max(previous + 1);
            previous = row.seq;
        }
        self.history
            .latest
            .sort_by_key(|_, id| self.history.rows[id].seq);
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
        if first
            && self
                .threads
                .get(key)
                .is_some_and(|t| t.owned() || !t.queued_uploads.is_empty() || t.recovery.is_some())
        {
            return;
        }
        let known = self.history.latest.contains_key(key);
        let cursor = next.filter(|s| !s.is_empty());
        for (index, turn) in turns.into_iter().enumerate() {
            let local = turn
                .client_id
                .as_deref()
                .is_some_and(|s| s.starts_with("agent-"));
            let mut row = Exchange::from_turn(key, &session.cwd, turn);
            if !first || index > 0 {
                let rows = &mut self.history.rows;
                let previous = if known
                    && let Some(existing) = rows
                        .values()
                        .rev()
                        .find(|r| r.key == *key && r.turn == row.turn)
                {
                    existing.id.clone()
                } else {
                    if first {
                        row.unload();
                    }
                    let id = row.id.clone();
                    rows.insert(id.clone(), row);
                    id
                };
                if first && index == 1 {
                    rows[&self.history.latest[key]].previous = Some(previous);
                }
                continue;
            }
            if let Some(prev) = self
                .history
                .latest
                .get(key)
                .map(|id| &self.history.rows[id])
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
            if !self.history.subscribers.contains_key(key) {
                thread.release_activity();
                row.unload();
            }
            self.threads.insert(key.clone(), thread);
            if let Some(previous) = self.history.latest.insert(key.clone(), row.id.clone()) {
                self.history.rows[&previous].unload();
            }
            row.revision = self.notify();
            row.answered = row.revision;
            self.history.rows.insert(row.id.clone(), row);
        }
        if let Some(cursor) = cursor {
            self.history.cursors.insert(key.clone(), cursor);
        } else {
            self.history.cursors.remove(key);
        }
    }
}

impl Engine {
    pub(super) async fn list(
        &self,
        name: &str,
        cursor: Option<&str>,
    ) -> Result<(Vec<Session>, Option<String>)> {
        if let Some(api) = self.codex.get(name) {
            return api.sessions(cursor, PAGE + 1, None, None, false).await;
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
                .history
                .recent()
                .nth(PAGE - 1)
                .map_or(0, |r| r.created);
            let bound = history
                .pending
                .last()
                .map_or(cutoff, |(_, s)| s.updated.max(cutoff));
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
            let sources = history
                .pending
                .values()
                .rev()
                .take_while(|s| s.updated >= cutoff)
                .take(4);
            let pages = join_all(sources.cloned().map(|mut session| async move {
                let page = self.turns(&mut session, None, 2).await;
                (session, page)
            }))
            .await;
            if pages.is_empty() {
                break;
            }
            let mut store = self.store.lock();
            for (session, page) in pages {
                history.pending.pop();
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
        if store.history.failure != problem {
            store.history.failure = problem;
            store.notify();
        }
    }

    pub async fn open_chat(&self, key: &str) -> Result<()> {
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
            let (turns, next, goal) = self.turns(&mut session, None, 2).await?;
            let mut store = self.store.lock();
            store.import(session, turns, next, goal, true);
            store.sort_rows();
            history.pending.shift_remove(key);
            anyhow::ensure!(store.threads.contains_key(key), "Conversation unavailable.");
        }
        drop(history);
        let unloaded = {
            let store = self.store.lock();
            store
                .history
                .latest
                .get(key)
                .map(|id| &store.history.rows[id])
                .filter(|row| row.body.is_none())
                .map(|row| (row.id.clone(), row.turn.clone()))
        };
        if let Some((id, turn)) = unloaded {
            let content = self.exchange(key, &turn).await?;
            let mut store = self.store.lock();
            if store.history.latest.get(key) == Some(&id) {
                let row = &mut store.history.rows[&id];
                if row.body.is_none() && row.turn == turn {
                    row.load(content);
                }
            }
        }
        Ok(())
    }

    pub async fn reference(&self, id: &str) -> Result<Exchange> {
        let source = {
            let store = self.store.lock();
            let history = &store.history;
            if history.rows.contains_key(id) {
                None
            } else {
                let child = history
                    .rows
                    .values()
                    .find(|r| r.parent == id)
                    .context("Original message unavailable.")?;
                let cursor = history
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
                let row = Exchange::from_turn(&session.key, &session.cwd, turn);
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
            let row = store.history.row(id)?;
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

    pub async fn message(&self, id: &str) -> Result<Exchange> {
        let mut row = self.store.lock().history.row(id)?.clone();
        if row.body.is_none() {
            row.load(self.exchange(&row.key, &row.turn).await?);
        }
        Ok(row)
    }

    pub async fn previous(&self, before: &str) -> Result<Option<Exchange>> {
        let paging = self.paging.lock().await;
        let id = loop {
            let (mut session, cursor) = {
                let store = self.store.lock();
                let history = &store.history;
                let (end, _, row) = history
                    .rows
                    .get_full(before)
                    .context("Original message unavailable.")?;
                if let Some(previous) = &row.previous {
                    break previous.clone();
                }
                if let Some(previous) = history.rows[..end]
                    .values()
                    .rev()
                    .find(|r| r.key == row.key)
                {
                    break previous.id.clone();
                }
                let Some(cursor) = history.cursors.get(&row.key) else {
                    return Ok(None);
                };
                (store.threads[&row.key].session.clone(), cursor.clone())
            };
            let (turns, next, _) = self.turns(&mut session, Some(&cursor), 1).await?;
            anyhow::ensure!(next.as_ref() != Some(&cursor), "Previous turn unavailable.");
            let mut store = self.store.lock();
            store.import(session, turns, next, None, false);
            store.sort_rows();
        };
        drop(paging);
        self.message(&id).await.map(Some)
    }

    pub async fn image(&self, request: &str, index: usize) -> Result<String> {
        let row = self.message(request).await?;
        let image = row.body().images.get(index).context("Image unavailable.")?;
        let (provider, id) = row.key.split_once(':').context("Missing provider.")?;
        let api = self.codex.get(provider).context("Provider unavailable.")?;
        api.image(id, &row.turn, image).await
    }
}
