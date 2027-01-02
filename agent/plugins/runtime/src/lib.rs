mod process;
mod registry;
mod suggestions;

use agent_engine::{Storage, ThreadCreated, ThreadListener};
use agent_plugin_sdk::{Contribution, Event, Hook};
use notify::RecommendedWatcher;
use process::{Scope, invoke};
pub use registry::{Registry, USAGE, manage};
use std::{
    path::{Path, PathBuf},
    sync::Arc,
};
pub use suggestions::can_suggest;
use tokio::sync::watch;

pub struct Runtime {
    directory: PathBuf,
    registry: watch::Sender<Registry>,
    _watcher: Option<RecommendedWatcher>,
    suggestions: suggestions::Cache,
}

impl Runtime {
    pub fn new(home: &Path) -> Arc<Self> {
        let registry = watch::Sender::new(Registry::default());
        let watcher = Storage::new(home)
            .and_then(|storage| registry::observe(storage, registry.clone()))
            .map_err(|error| eprintln!("Could not watch plugins: {error}"))
            .ok();
        Arc::new(Self {
            directory: registry::directory(home),
            registry,
            _watcher: watcher,
            suggestions: Default::default(),
        })
    }

    pub fn changes(&self) -> watch::Receiver<Registry> {
        self.registry.subscribe()
    }

    pub fn thread_listener(self: &Arc<Self>) -> ThreadListener {
        let runtime = self.clone();
        Arc::new(move |ThreadCreated { thread, input }| {
            let mut changes = runtime.changes();
            let registry = changes.borrow_and_update();
            let version = registry.version(Hook::ThreadCreated);
            let paths: Vec<_> = registry
                .subscribers(Hook::ThreadCreated)
                .map(|name| runtime.directory.join(name))
                .collect();
            drop(registry);
            if paths.is_empty() {
                return;
            }
            let input = input.to_owned();
            tokio::spawn(async move {
                for path in paths {
                    let handle = async {
                        let event = Event::ThreadCreated {
                            input: input.clone(),
                        };
                        let result = invoke(&path, event, Scope::Thread(&thread)).await?;
                        if let Contribution::NameIfEmpty(name) = result
                            && thread.name().await?.is_none()
                        {
                            thread.set_name(&name).await?;
                        }
                        anyhow::Ok(())
                    };
                    tokio::select! {
                        biased;
                        _ = changes.wait_for(|r| r.version(Hook::ThreadCreated) != version) => return,
                        result = handle => if let Err(error) = result {
                            eprintln!("Plugin {} failed: {error}", path.display());
                        }
                    }
                }
            });
        })
    }
}
