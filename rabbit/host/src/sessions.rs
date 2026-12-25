use crate::{
    access::Access,
    claude,
    codex::Codex,
    config::Config,
    delivery::Receipts,
    now,
    turn::{Session, Thread},
};
use anyhow::{Context, Result, bail};
use futures_util::future::join_all;
use indexmap::IndexMap;
use parking_lot::Mutex;
use serde::Serialize;
use std::{
    collections::{HashMap, HashSet},
    path::PathBuf,
    sync::Arc,
    time::Instant,
};
use tokio::sync::{Mutex as AsyncMutex, watch};

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Info<'a> {
    computer: &'a str,
    workspace: &'a std::path::Path,
    default_provider: &'a str,
    available: IndexMap<&'a str, &'a str>,
}

pub struct Host {
    pub access: Access,
    pub config: Config,
    pub codex: HashMap<String, Arc<Codex>>,
    pub store: Mutex<Store>,
    pub receipts: Mutex<Receipts>,
    pub locks: Mutex<HashSet<String>>,
    scans: HashMap<String, AsyncMutex<Option<Instant>>>,
    computer: String,
}

pub struct Store {
    pub threads: HashMap<String, Thread>,
    online: HashSet<String>,
    pub version: u64,
    revision: watch::Sender<u64>,
}

impl Store {
    pub fn online(&self, session: &Session) -> bool {
        session
            .key
            .split_once(':')
            .is_some_and(|(p, _)| self.online.contains(p))
    }
    pub fn changed(&mut self, key: &str, home: bool) {
        let mut revision = 0;
        self.revision.send_modify(|v| {
            *v += 1;
            revision = *v
        });
        if home {
            self.version = revision;
        }
        if let Some(thread) = self.threads.get_mut(key) {
            thread.version = revision;
        }
    }
    pub fn subscribe(&self) -> watch::Receiver<u64> {
        self.revision.subscribe()
    }
    fn merge_one(&mut self, mut session: Session) {
        let key = session.key.clone();
        let thread = self.threads.entry(key.clone()).or_default();
        let old = &thread.session;
        if thread.turn.as_ref().is_some_and(|r| r.local && r.stopped) && !session.busy {
            session.updated = session.updated.max(old.updated)
        }
        if thread.managed()
            || old.updated > session.updated && now().saturating_sub(old.updated) < 5000
        {
            if old.title == session.title && old.pinned == session.pinned {
                return;
            }
            thread.session.title = session.title;
            thread.session.pinned = session.pinned;
        } else {
            if old == &session {
                return;
            }
            if old.updated != session.updated || old.busy != session.busy {
                thread.turn = None;
            }
            thread.session = session;
        }
        self.changed(&key, true);
    }
    fn merge(&mut self, name: &str, history: Result<Vec<Session>>) {
        let Ok(history) = history else {
            if self.online.remove(name) {
                self.changed("", true)
            }
            return;
        };
        let mut changed = self.online.insert(name.to_owned());
        let mut seen = HashSet::new();
        for session in history {
            seen.insert(session.key.clone());
            self.merge_one(session);
        }
        self.threads.retain(|key, t| {
            let remove = key.split_once(':').is_some_and(|(id, _)| id == name)
                && !seen.contains(key)
                && t.removable();
            changed |= remove;
            !remove
        });
        if changed {
            self.changed("", true)
        }
    }
}

impl Host {
    pub fn new(config: Config, socket: Option<PathBuf>) -> Result<Arc<Self>> {
        let access = Access::new(&config.home)?;
        let version = now();
        let scans = config
            .providers
            .keys()
            .map(|k| (k.clone(), AsyncMutex::new(None)))
            .collect();
        let computer = hostname::get()?
            .to_string_lossy()
            .split('.')
            .next()
            .unwrap_or_default()
            .to_owned();
        Ok(Arc::new_cyclic(|host| {
            let codex = config
                .providers
                .iter()
                .filter(|(_, p)| p.codex)
                .map(|(name, p)| {
                    (
                        name.clone(),
                        Arc::new(Codex::new(
                            name.clone(),
                            p.home.clone(),
                            socket.clone(),
                            host.clone(),
                        )),
                    )
                })
                .collect();
            Self {
                config,
                access,
                computer,
                codex,
                scans,
                store: Mutex::new(Store {
                    threads: HashMap::new(),
                    online: HashSet::new(),
                    version,
                    revision: watch::channel(version).0,
                }),
                receipts: Mutex::default(),
                locks: Mutex::default(),
            }
        }))
    }

    pub fn info(&self, store: &Store) -> Info<'_> {
        let available = self
            .config
            .providers
            .iter()
            .filter(|(name, _)| store.online.contains(*name))
            .map(|(name, p)| (name.as_str(), p.label.as_str()))
            .collect();
        Info {
            computer: &self.computer,
            workspace: &self.config.home,
            default_provider: &self.config.default,
            available,
        }
    }

    async fn history(&self, name: &str, only: Option<&str>) -> Result<Vec<Session>> {
        if let Some(api) = self.codex.get(name) {
            api.list(only).await
        } else {
            claude::list(&self.config.providers[name].home, name, only).await
        }
    }

    async fn scan(&self, name: &str) {
        let started = Instant::now();
        let mut published = self.scans[name].lock().await;
        if published.is_some_and(|time| time >= started) {
            return;
        }
        let history = self.history(name, None).await;
        self.store.lock().merge(name, history);
        *published = Some(Instant::now());
    }

    pub fn disconnected(&self, name: &str) {
        let mut store = self.store.lock();
        let mut lost = vec![];
        for (key, thread) in &mut store.threads {
            if key.split_once(':').is_some_and(|(n, _)| n == name) && thread.managed() {
                thread.disconnected = true;
                thread.queue.invalidate();
                thread.session.waiting = false;
                if let Some(run) = &mut thread.turn {
                    run.approvals.clear();
                }
                lost.push(key.clone());
            }
        }
        for key in lost {
            store.changed(&key, true);
        }
    }

    pub async fn prepare(&self, key: &str, force: bool, attention: bool) -> Result<()> {
        let (name, id) = key.split_once(':').context("Missing thread.")?;
        if !self.config.providers.contains_key(name) {
            bail!(crate::Missing("This agent is no longer configured."))
        }
        let api = self.codex.get(name);
        if force || !self.store.lock().threads.contains_key(key) {
            let session = self
                .history(name, Some(id))
                .await?
                .into_iter()
                .find(|s| s.key == key);
            let mut store = self.store.lock();
            if store.online.insert(name.into()) {
                store.changed("", true)
            }
            if let Some(session) = session {
                store.merge_one(session);
            } else if store.threads.get(key).is_some_and(Thread::removable) {
                store.threads.remove(key);
                store.changed(key, true);
            }
        }
        {
            let store = self.store.lock();
            if !store.threads.contains_key(key) {
                if !store.online.contains(name) {
                    bail!("Agent unavailable on host.")
                }
                bail!(crate::Missing(
                    "Thread no longer available. Describe the work again."
                ))
            }
        }
        if self.reconcile(key).await? {
            return Ok(());
        }
        if !attention && let Some(api) = api {
            self.update_goal(key, api.goal(id).await?);
        }
        self.read(key, force).await
    }

    pub async fn scan_all(&self) -> Result<()> {
        join_all(self.config.providers.keys().map(|name| self.scan(name))).await;
        let keys: Vec<_> = {
            let store = self.store.lock();
            store
                .threads
                .iter()
                .filter(|(_, t)| t.managed() && t.needs_sync() && store.online(&t.session))
                .map(|(key, _)| key.clone())
                .collect()
        };
        for key in keys {
            self.reconcile(&key).await?;
        }
        Ok(())
    }

    async fn reconcile(&self, key: &str) -> Result<bool> {
        if !self
            .store
            .lock()
            .threads
            .get(key)
            .is_some_and(Thread::needs_sync)
        {
            return Ok(false);
        }
        let (provider, id) = key.split_once(':').context("Missing thread.")?;
        let api = self
            .codex
            .get(provider)
            .context("Agent unavailable on host.")?;
        let _guard = api.reconnecting.lock().await;
        let (disconnected, revision) = {
            let store = self.store.lock();
            let Some(t) = store.threads.get(key).filter(|t| t.needs_sync()) else {
                return Ok(false);
            };
            (t.disconnected, t.queue.revision)
        };
        if !disconnected {
            self.load_queue(api, key, id, revision).await?;
            return Ok(false);
        }
        let active = api.reattach(id).await?;
        let version = self
            .store
            .lock()
            .threads
            .get(key)
            .context("Session no longer available.")?
            .version;
        let (goal, latest, queue) = tokio::try_join!(api.goal(id), api.read(id), api.queue(id))?;
        let mut store = self.store.lock();
        let Some(t) = store.threads.get_mut(key) else {
            return Ok(false);
        };
        if !t.disconnected || t.queue.revision != revision {
            return Ok(true);
        }
        if t.version != version {
            t.disconnected = false;
            if let Some(run) = &mut t.turn {
                run.queue = Some(queue);
            }
            store.changed(key, true);
            return Ok(false);
        }
        if let Some(mut run) = latest {
            run.local = true;
            if let Some(old) = &mut t.turn
                && old.id == run.id
            {
                if run.question.is_empty() {
                    run.question = std::mem::take(&mut old.question);
                }
                if run.answer.is_empty() {
                    run.answer = std::mem::take(&mut old.answer);
                    run.part = std::mem::take(&mut old.part);
                }
                run.approvals = std::mem::take(&mut old.approvals);
            }
            t.session.busy = run.busy;
            t.session.waiting = !run.approvals.is_empty();
            t.turn = Some(run);
        } else if !active {
            t.finish("", false);
        }
        t.disconnected = false;
        t.goal = goal;
        t.queue.invalidate();
        if let Some(run) = &mut t.turn {
            run.queue = Some(queue);
        }
        store.changed(key, true);
        Ok(true)
    }

    pub async fn read(&self, key: &str, force: bool) -> Result<()> {
        let (name, id) = key.split_once(':').context("Missing thread.")?;
        let api = self.codex.get(name);
        let (version, reload, queue) = {
            let store = self.store.lock();
            let t = store
                .threads
                .get(key)
                .context("Session no longer available.")?;
            if t.needs_sync() {
                return Ok(());
            }
            let reload = t
                .turn
                .as_ref()
                .is_none_or(|r| !r.local && (force || t.session.busy));
            let queue = api.is_some()
                && !t.queue.pending
                && t.turn
                    .as_ref()
                    .is_some_and(|r| (r.busy || r.stopped) && (force || r.queue.is_none()));
            (t.version, reload, queue)
        };
        if !reload && !queue {
            return Ok(());
        }
        let mut run = if !reload {
            None
        } else if let Some(api) = api {
            api.read(id).await?
        } else {
            claude::read(&self.config.providers[name].home, id).await?
        };
        let pending = if let Some(api) = api
            && (queue || run.as_ref().is_some_and(|r| r.busy || r.stopped))
        {
            Some(api.queue(id).await?)
        } else {
            None
        };
        let mut store = self.store.lock();
        let t = store
            .threads
            .get_mut(key)
            .context("Session no longer available.")?;
        if t.version != version {
            return Ok(());
        }
        if let Some(r) = &mut run {
            r.queue = pending;
        } else if let Some(r) = &mut t.turn
            && let Some(q) = pending
            && !t.queue.pending
            && r.queue.as_ref() != Some(&q)
        {
            r.queue = Some(q);
            store.changed(key, false);
            return Ok(());
        }
        let Some(run) = run else { return Ok(()) };
        if t.turn
            .as_ref()
            .is_some_and(|r| r.view(None) == run.view(None))
        {
            return Ok(());
        }
        let changed = t.session.busy != run.busy;
        t.session.busy = run.busy;
        if !run.busy {
            t.session.waiting = false;
        }
        t.turn = Some(run);
        store.changed(key, changed);
        Ok(())
    }
}
