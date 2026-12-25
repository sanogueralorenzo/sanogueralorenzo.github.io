use crate::{
    access::Access,
    claude,
    codex::{Codex, goals::Goal},
    config::Config,
    delivery::Receipts,
    home::{Directory, directory},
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

#[derive(Serialize)]
pub struct Home<'a> {
    #[serde(flatten)]
    info: Info<'a>,
    pub version: u64,
    #[serde(skip_serializing_if = "Option::is_none")]
    home: Option<Directory<'a>>,
    pub watching: bool,
}

pub struct Host {
    pub access: Access,
    pub config: Config,
    pub codex: HashMap<String, Arc<Codex>>,
    pub store: Mutex<Store>,
    pub receipts: Mutex<Receipts>,
    pub locks: Mutex<HashSet<String>>,
    scans: HashMap<String, AsyncMutex<()>>,
    computer: String,
}

pub struct Store {
    pub threads: HashMap<String, Thread>,
    online: HashSet<String>,
    pub version: u64,
    revision: watch::Sender<u64>,
}

impl Store {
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
    fn merge(&mut self, name: &str, history: Result<Vec<Session>>) {
        let Ok(history) = history else {
            if self.online.remove(name) {
                self.changed("", true)
            }
            return;
        };
        let mut changed = self.online.insert(name.to_owned());
        let mut seen = HashSet::new();
        for mut session in history {
            let key = session.key.clone();
            seen.insert(key.clone());
            let thread = self.threads.entry(key.clone()).or_default();
            let old = &thread.session;
            if thread.turn.as_ref().is_some_and(|r| r.local && r.stopped) && !session.busy {
                session.updated = session.updated.max(old.updated)
            }
            if thread.owned()
                || old.updated > session.updated && now().saturating_sub(old.updated) < 5000
            {
                if old.title == session.title && old.pinned == session.pinned {
                    continue;
                }
                thread.session.title = session.title;
                thread.session.pinned = session.pinned;
            } else {
                if old == &session {
                    continue;
                }
                if old.updated != session.updated || old.busy != session.busy {
                    thread.turn = None;
                }
                thread.session = session;
            }
            self.changed(&key, true);
        }
        self.threads.retain(|key, t| {
            let remove = key.split_once(':').is_some_and(|(id, _)| id == name)
                && !seen.contains(key)
                && !t.session.busy
                && now().saturating_sub(t.session.updated) > 30000;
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
            .map(|k| (k.clone(), AsyncMutex::new(())))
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

    pub fn home<'a>(&'a self, store: &'a Store, version: u64) -> Home<'a> {
        let home = (store.version != version).then(|| {
            let sessions = store
                .threads
                .values()
                .map(|t| &t.session)
                .filter(|s| {
                    s.key
                        .split_once(':')
                        .is_some_and(|(p, _)| store.online.contains(p))
                })
                .collect();
            directory(&self.config, sessions)
        });
        let watching = store
            .threads
            .values()
            .any(|t| t.turn.as_ref().is_some_and(|r| r.local) && t.watching());
        Home {
            info: self.info(store),
            version: store.version,
            home,
            watching,
        }
    }

    async fn scan(&self, name: &str) {
        let lock = &self.scans[name];
        let Ok(_guard) = lock.try_lock() else {
            drop(lock.lock().await);
            return;
        };
        let history = if let Some(api) = self.codex.get(name) {
            api.list(None).await
        } else {
            claude::list(&self.config.providers[name].home, name).await
        };
        self.store.lock().merge(name, history);
    }

    pub async fn scan_all(&self) {
        join_all(self.config.providers.keys().map(|name| self.scan(name))).await;
    }

    pub fn disconnected(&self, name: &str) {
        let mut store = self.store.lock();
        let mut lost = vec![];
        for (key, thread) in &mut store.threads {
            if key.split_once(':').is_some_and(|(n, _)| n == name) && thread.owned() {
                thread.finish("Codex disconnected.", false);
                thread.turn = None;
                lost.push(key.clone());
            }
        }
        for key in lost {
            store.changed(&key, true);
        }
    }

    pub fn update_goal(&self, key: &str, goal: Option<Goal>) {
        let mut store = self.store.lock();
        if let Some(t) = store.threads.get_mut(key)
            && t.goal != goal
        {
            t.goal = goal;
            let home = !t.session.busy;
            store.changed(key, home);
        }
    }
    pub fn refresh_queue(self: &Arc<Self>, key: &str) {
        let Some((name, id)) = key.split_once(':') else {
            return;
        };
        let Some(api) = self.codex.get(name).cloned() else {
            return;
        };
        let revision = {
            let mut store = self.store.lock();
            let Some(t) = store.threads.get_mut(key) else {
                return;
            };
            if !t.turn.as_ref().is_some_and(|r| r.busy || r.stopped) {
                return;
            }
            t.queue_revision += 1;
            t.queue_pending = true;
            t.queue_revision
        };
        let host = self.clone();
        let (key, id) = (key.to_owned(), id.to_owned());
        tokio::spawn(async move {
            let queue = api.queue(&id).await.ok();
            let mut store = host.store.lock();
            if let Some(t) = store.threads.get_mut(&key)
                && t.queue_revision == revision
            {
                t.queue_pending = false;
                if let Some(run) = &mut t.turn {
                    run.queue = queue;
                    let home = !run.busy;
                    store.changed(&key, home);
                }
            }
        });
    }

    pub async fn prepare(&self, key: &str, force: bool, attention: bool) -> Result<()> {
        let (name, id) = key.split_once(':').context("Missing thread.")?;
        if !self.config.providers.contains_key(name) {
            bail!(crate::Missing("This agent is no longer configured."))
        }
        if force || !self.store.lock().threads.contains_key(key) {
            self.scan(name).await;
        }
        let api = self.codex.get(name);
        if !self.store.lock().threads.contains_key(key)
            && let Some(api) = api
            && let Some(session) = api.list(Some(id)).await?.into_iter().find(|s| s.key == key)
        {
            self.store
                .lock()
                .threads
                .entry(key.into())
                .or_insert_with(|| Thread {
                    session,
                    ..Default::default()
                });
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
        if !attention && let Some(api) = api {
            self.update_goal(key, api.goal(id).await?);
        }
        Ok(())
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
            let reload = t
                .turn
                .as_ref()
                .is_none_or(|r| !r.local && (force || t.session.busy));
            let queue = api.is_some()
                && !t.queue_pending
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
            && !t.queue_pending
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
