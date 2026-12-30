mod api;
mod config;
mod event;
pub(crate) mod http;
mod queue;
mod request;
mod session;
mod worktree;

use crate::{
    agent::{Commands, process::Cancel},
    server::ApiResult,
};
use axum::http::StatusCode;
pub use config::Config;
use event::{Event, Kind, PullKey};
use queue::Queue;
use serde::Serialize;
use std::{
    collections::BTreeMap,
    path::{Path, PathBuf},
    sync::{Arc, Mutex},
};
use tokio::sync::{Notify, Semaphore, watch};

#[derive(Serialize)]
pub struct Health {
    pending: usize,
    replies: u64,
    error: Option<String>,
}

pub struct Github {
    runner: Arc<Runner>,
}

impl Github {
    pub fn new(home: &Path, commands: Commands, Config { repos }: Config) -> Self {
        let (cancel, _) = watch::channel(false);
        Self {
            runner: Arc::new(Runner {
                worktrees: home.join("worktrees/github"),
                commands,
                repos,
                cancel,
                queue: Mutex::new(Queue::default()),
                idle: Notify::new(),
                limit: Semaphore::new(8),
            }),
        }
    }

    pub fn health(&self) -> Health {
        let queue = self.runner.queue.lock().unwrap();
        Health {
            pending: queue.pending,
            replies: queue.replies,
            error: queue.error.clone(),
        }
    }

    fn submit(&self, mut event: Event) -> ApiResult<bool> {
        event.repo.make_ascii_lowercase();
        if !self.runner.repos.contains_key(&event.repo)
            || !event.is_request(&self.runner.commands)?
        {
            return Ok(false);
        }
        let mut queue = self.runner.queue.lock().unwrap();
        if queue.contains(&event) {
            return Ok(true);
        }
        if *self.runner.cancel.borrow() || queue.pending >= 100 {
            return Err((StatusCode::SERVICE_UNAVAILABLE, "GitHub queue unavailable"));
        }
        queue.submit(self.runner.clone(), event);
        Ok(true)
    }

    pub async fn close(&self) {
        self.runner.cancel.send_replace(true);
        loop {
            let idle = self.runner.idle.notified();
            if self.runner.queue.lock().unwrap().pending == 0 {
                return;
            }
            idle.await;
        }
    }
}

struct Runner {
    worktrees: PathBuf,
    commands: Commands,
    repos: BTreeMap<String, PathBuf>,
    cancel: Cancel,
    queue: Mutex<Queue>,
    idle: Notify,
    limit: Semaphore,
}
