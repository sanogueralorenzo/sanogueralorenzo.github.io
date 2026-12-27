use crate::{
    access::Access,
    codex::Codex,
    config::Config,
    delivery::Receipts,
    now,
    turn::{ModelSettings, Thread},
};
use anyhow::{Context, Result};

use crate::{
    feed::{Feed, History},
    pins::Pins,
};
use parking_lot::Mutex;
use std::{
    collections::{HashMap, HashSet},
    path::PathBuf,
    sync::Arc,
};
use tokio::sync::watch;

pub struct Host {
    pub access: Access,
    pub config: Config,
    pub codex: HashMap<String, Arc<Codex>>,
    pub store: Mutex<Store>,
    pub pin_sync: tokio::sync::Mutex<crate::claude::Catalog>,
    pub paging: tokio::sync::Mutex<History>,
    pub receipts: Mutex<Receipts>,
    pub locks: Mutex<HashSet<String>>,
    pub computer: String,
}

pub struct Store {
    pub feed: Feed,
    pub pins: Pins,
    pub pins_changed: u64,
    pub alerts: tokio::sync::mpsc::UnboundedSender<serde_json::Value>,
    pub threads: HashMap<String, Thread>,
    pub version: u64,
    revision: watch::Sender<u64>,
}

impl Store {
    pub fn set_model(&mut self, key: &str, settings: &ModelSettings) {
        if let Some(thread) = self.threads.get_mut(key)
            && thread.session.settings != *settings
        {
            thread.session.settings.clone_from(settings);
            self.notify_latest(key);
        }
    }

    pub fn notify_latest(&mut self, key: &str) {
        let revision = self.notify();
        if let Some(id) = self.feed.latest.get(key) {
            self.feed.rows[id].revision = revision;
        }
    }

    pub fn notify(&mut self) -> u64 {
        let mut revision = 0;
        self.revision.send_modify(|v| {
            *v += 1;
            revision = *v
        });
        self.version = revision;
        revision
    }
    pub fn changed(&mut self, key: &str, _home: bool) {
        let revision = self.notify();
        if let Some(thread) = self.threads.get_mut(key) {
            thread.version = revision;
            self.feed.sync(thread, revision, &self.alerts);
        }
    }
    pub fn has_clients(&self) -> bool {
        self.revision.receiver_count() > 1
    }
    pub fn subscribe(&self) -> watch::Receiver<u64> {
        self.revision.subscribe()
    }
}

impl Host {
    pub fn new(config: Config, socket: Option<PathBuf>) -> Result<Arc<Self>> {
        let access = Access::new(&config.home)?;
        let version = now();
        let alerts = crate::push::start(access.clone(), socket.is_some());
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

                pin_sync: Default::default(),
                paging: Default::default(),
                store: Mutex::new(Store {
                    threads: HashMap::new(),
                    feed: Feed::default(),
                    alerts,
                    pins: Pins::new(),
                    pins_changed: version,

                    version,
                    revision: watch::channel(version).0,
                }),
                receipts: Mutex::default(),
                locks: Mutex::default(),
            }
        }))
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
                if run.busy && run.progress.is_empty() {
                    run.progress = std::mem::take(&mut old.progress);
                }
                run.approvals = std::mem::take(&mut old.approvals);
            }
            t.session.busy = run.busy;
            t.session.waiting = !run.approvals.is_empty();
            t.turn = Some(run);
        } else if !active {
            t.finish("Delivery interrupted. Check before sending again.", false);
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

    pub fn run(self: &Arc<Self>) {
        let host = self.clone();
        let mut changes = self.store.lock().subscribe();
        tokio::spawn(async move {
            host.observe();
            host.recent().await;
            loop {
                changes.borrow_and_update();
                let lost = host
                    .store
                    .lock()
                    .threads
                    .iter()
                    .filter(|(_, t)| t.needs_sync())
                    .map(|(key, _)| key.clone())
                    .collect::<Vec<_>>();
                if lost.is_empty() {
                    if changes.changed().await.is_err() {
                        return;
                    }
                } else {
                    for key in lost {
                        let _ = host.reconcile(&key).await;
                    }
                    tokio::time::sleep(std::time::Duration::from_secs(2)).await
                }
            }
        });
    }
}
