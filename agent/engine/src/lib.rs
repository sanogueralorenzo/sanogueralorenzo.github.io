mod claude;
mod codex;
mod config;
mod delivery;
mod execution;
mod generation;
mod history;
mod pins;
mod queue;
mod sessions;
mod sharing;
mod storage;
mod turn;

pub use codex::{
    CodexThread, Model, Models, ThreadCreated, ThreadListener,
    goals::{Goal, GoalAction},
    messages::{Queued, message},
    realtime::Realtime,
};
pub use config::{Command, Config, DefaultChange, Route};
pub use delivery::{Delivery, Destination, SendMessage};
pub use execution::{Activity, Decision, Execution, ExecutionError, Executor, session_url};
pub use generation::Generation;
pub use history::{ContextTurn, Exchange, PAGE, State, Subscription, Summary};
pub use queue::{QueueAction, QueueChange, Recovery};
pub use sessions::{Engine, Event, EventKind, Store};
pub use sharing::{MEDIA_MB, Shared};
pub use storage::Storage;
pub use turn::{Control, ModelSettings, Session, Thread, Turn};

use std::time::{SystemTime, UNIX_EPOCH};

#[derive(Clone, Debug, thiserror::Error)]
pub enum CommandError {
    #[error("Delivery unconfirmed.")]
    Unconfirmed,
    #[error("This turn is still starting.")]
    Starting,
    #[error("The turn changed or stopped.")]
    TurnChanged,
    #[error("Model unavailable.")]
    ModelUnavailable,
    #[error("{0}")]
    Other(String),
}

pub fn now() -> u64 {
    SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .unwrap_or_default()
        .as_millis() as u64
}
