mod config;
mod conversation;
pub(crate) mod events;
pub(crate) mod http;
mod jobs;
mod message;
mod runtime;
mod session;
mod worktree;

use crate::agent::errors::HookError;
pub use config::Config;
use runtime::Runtime;
use serde::Serialize;
use std::{path::Path, sync::Arc};
use tokio::sync::broadcast;

const RECENT: usize = 512;

#[derive(Serialize)]
pub struct Health {
    error: Option<HookError>,
}
#[derive(Serialize)]
struct History {
    after: Option<String>,
}
#[derive(Serialize)]
struct Claimed {
    claimed: bool,
    #[serde(skip_serializing_if = "std::ops::Not::not")]
    cancelled: bool,
}

pub struct Slack {
    runtime: Arc<Runtime>,
}
impl Slack {
    pub fn new(home: &Path, config: Config) -> Self {
        Self {
            runtime: Runtime::new(config, home.join("worktrees/slack")),
        }
    }
    pub fn health(&self) -> Health {
        Health {
            error: self.runtime.last_error(),
        }
    }
    pub fn events(&self) -> broadcast::Receiver<String> {
        self.runtime.events.subscribe()
    }
    pub async fn close(&self) {
        self.runtime.close().await;
    }
}
