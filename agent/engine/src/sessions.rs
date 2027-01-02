use crate::{
    Exchange, Session, Storage, ThreadListener,
    codex::Codex,
    config::{Config, Route},
    delivery::Receipts,
    history::{History, HistoryLog},
    now,
    pins::Pins,
    turn::{ModelSettings, Thread},
};
use anyhow::{Context, Result};

use parking_lot::Mutex;
use std::{
    collections::{HashMap, HashSet},
    path::PathBuf,
    sync::Arc,
};
use tokio::sync::{broadcast, watch};

#[derive(Clone, Debug)]
pub struct Event {
    pub session: String,
    pub request: String,
    pub turn: String,
    pub title: String,
    pub kind: EventKind,
}

#[derive(Clone, Debug)]
pub enum EventKind {
    ApprovalRequested { id: String, text: String },
    Completed,
    Failed(String),
    Stopped,
}

pub struct Engine {
    pub(crate) storage: Storage,
    pub config: Config,
    pub(crate) codex: HashMap<String, Arc<Codex>>,
    pub(crate) store: Mutex<Store>,
    pub(crate) pin_sync: tokio::sync::Mutex<crate::claude::Catalog>,
    pub(crate) idle: tokio::sync::Notify,
    pub(crate) observation: Mutex<std::sync::Weak<crate::history::Observation>>,
    pub(crate) uploads: tokio::sync::OnceCell<tempfile::TempDir>,
    pub(crate) paging: tokio::sync::Mutex<History>,
    pub(crate) receipts: Mutex<Receipts>,
    pub(crate) locks: Mutex<HashSet<String>>,
}

pub struct Store {
    pub(crate) history: HistoryLog,
    pub(crate) pins: Pins,
    pub pins_changed: u64,
    pub defaults: Option<Route>,
    pub defaults_changed: u64,
    events: broadcast::Sender<Event>,
    pub(crate) threads: HashMap<String, Thread>,
    pub version: u64,
    changes: watch::Sender<()>,
}

impl Store {
    pub fn thread(&self, key: &str) -> Option<&Thread> {
        self.threads.get(key)
    }

    pub fn exchange(&self, id: &str) -> Option<&Exchange> {
        self.history.rows.get(id)
    }

    pub fn latest(&self, key: &str) -> Option<&Exchange> {
        self.exchange(self.history.latest.get(key)?)
    }

    pub fn subscribed(&self, key: &str) -> bool {
        self.history.subscribers.contains_key(key)
    }

    pub fn recent(&self) -> impl Iterator<Item = &Exchange> {
        self.history.recent()
    }

    pub fn pins(&self) -> impl Iterator<Item = &Session> {
        self.pins.values()
    }

    pub fn active(&self) -> bool {
        self.threads.values().any(Thread::watching)
    }

    pub fn summary_revision(&self) -> u64 {
        self.history.summary_revision
    }

    pub fn history_error(&self) -> Option<&str> {
        self.history.failure.as_deref()
    }

    pub(crate) fn set_model(&mut self, key: &str, settings: &ModelSettings) {
        if let Some(thread) = self.threads.get_mut(key)
            && thread.session.settings != *settings
        {
            thread.session.settings.clone_from(settings);
            self.notify_latest(key);
        }
    }

    pub(crate) fn notify_latest(&mut self, key: &str) {
        let revision = self.notify();
        if let Some(id) = self.history.latest.get(key) {
            self.history.rows[id].revision = revision;
        }
    }

    pub(crate) fn notify(&mut self) -> u64 {
        self.history.summary_revision = self.signal();
        self.version
    }

    pub(crate) fn signal(&mut self) -> u64 {
        self.version += 1;
        self.changes.send_replace(());
        self.version
    }

    pub(crate) fn progress_changed(&mut self, key: &str) {
        let revision = self.signal();
        if let Some(thread) = self.threads.get_mut(key) {
            thread.progress_revision = revision;
        }
    }

    pub(crate) fn activity_changed(&mut self, key: &str) {
        let revision = self.notify();
        let subscribed = self.subscribed(key);
        if let Some(thread) = self.threads.get_mut(key) {
            thread.activity_revision = revision;
            if !subscribed {
                thread.release_activity();
            }
        }
    }

    pub(crate) fn changed(&mut self, key: &str) {
        self.activity_changed(key);
        if let Some(thread) = self.threads.get_mut(key) {
            self.history.sync(thread, self.version, &self.events);
        }
    }

    pub(crate) fn has_clients(&self) -> bool {
        self.changes.receiver_count() > 1
    }

    pub(crate) fn subscribe(&self) -> watch::Receiver<()> {
        self.changes.subscribe()
    }
}

impl Engine {
    pub fn new(
        home: PathBuf,
        socket: Option<PathBuf>,
        on_thread_created: Option<ThreadListener>,
    ) -> Result<Arc<Self>> {
        let storage = Storage::new(&home)?;
        let (config, defaults) = Config::load(home, socket.is_some())?;
        Ok(Self::build(
            storage,
            config,
            Some(defaults),
            socket,
            on_thread_created,
        ))
    }

    pub(crate) fn build(
        storage: Storage,
        config: Config,
        defaults: Option<Route>,
        socket: Option<PathBuf>,
        on_thread_created: Option<ThreadListener>,
    ) -> Arc<Self> {
        let version = now();
        Arc::new_cyclic(|host| {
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
                            on_thread_created.clone(),
                        )),
                    )
                })
                .collect();
            Self {
                config,
                storage,
                codex,
                pin_sync: Default::default(),
                idle: Default::default(),
                observation: Default::default(),
                uploads: Default::default(),
                paging: Default::default(),
                store: Mutex::new(Store {
                    threads: HashMap::new(),
                    history: HistoryLog::default(),
                    events: broadcast::channel(128).0,
                    pins: Pins::new(),
                    pins_changed: version,
                    defaults,
                    defaults_changed: version,
                    version,
                    changes: watch::channel(()).0,
                }),
                receipts: Mutex::default(),
                locks: Mutex::default(),
            }
        })
    }

    pub(crate) fn disconnected(&self, name: &str) {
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
            store.changed(&key);
        }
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
        let (active, settings) = api.reattach(id).await?;
        let version = self
            .store
            .lock()
            .threads
            .get(key)
            .context("Request no longer available.")?
            .version();
        let (goal, latest, queue) = tokio::try_join!(api.goal(id), api.read(id), api.queue(id))?;
        let mut store = self.store.lock();
        let Some(t) = store.threads.get_mut(key) else {
            return Ok(false);
        };
        if !t.disconnected || t.queue.revision != revision {
            return Ok(true);
        }
        if t.version() != version {
            t.disconnected = false;
            if let Some(run) = &mut t.turn {
                run.set_queue(queue);
            }
            store.changed(key);
            return Ok(false);
        }
        t.session.settings = settings;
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
                }
                if run.busy {
                    run.uploads = std::mem::take(&mut old.uploads);
                }
                if run.busy && run.progress.is_empty() {
                    run.progress = std::mem::take(&mut old.progress);
                }
                run.approvals = std::mem::take(&mut old.approvals);
            }
            t.session.busy = run.busy;
            t.session.waiting = !run.approvals.is_empty();
            let client = run.client_id.clone();
            t.turn = Some(run);
            if let Some(client) = client {
                t.accept_upload(&client);
            }
        } else if !active {
            t.finish("Delivery interrupted. Check before sending again.", false);
        }
        t.disconnected = false;
        t.set_goal(goal);
        t.queue.invalidate();
        if let Some(run) = &mut t.turn {
            run.set_queue(queue);
        }
        store.changed(key);
        Ok(true)
    }

    pub fn read<T>(&self, f: impl FnOnce(&Store) -> T) -> T {
        f(&self.store.lock())
    }

    pub fn events(&self) -> broadcast::Receiver<Event> {
        self.store.lock().events.subscribe()
    }

    pub fn changes(&self) -> watch::Receiver<()> {
        self.store.lock().subscribe()
    }

    pub async fn run(self: Arc<Self>) {
        let mut changes = self.changes();
        let mut release = false;
        loop {
            changes.borrow_and_update();
            let lost = self
                .store
                .lock()
                .threads
                .iter()
                .filter(|(_, t)| t.needs_sync())
                .map(|(key, _)| key.clone())
                .collect::<Vec<_>>();
            if lost.is_empty() {
                tokio::select! {
                    _ = self.idle.notified() => release = true,
                    _ = changes.changed() => release = !self.store.lock().has_clients(),
                    _ = tokio::time::sleep(std::time::Duration::from_secs(2)), if release => {
                        self.release_history().await;
                        release = false;
                    }
                }
            } else {
                for key in lost {
                    let _ = self.reconcile(&key).await;
                }
                tokio::time::sleep(std::time::Duration::from_secs(2)).await
            }
        }
    }
}
