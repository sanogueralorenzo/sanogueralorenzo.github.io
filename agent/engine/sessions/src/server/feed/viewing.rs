use agent_engine::{Engine, Exchange, Store, Subscription, Thread};
use std::sync::Arc;

pub(super) enum View {
    Latest,
    New,
    Open(Subscription),
    Unavailable,
}

impl View {
    pub(super) fn selected<'a>(&self, store: &'a Store) -> Option<(&'a Exchange, &'a Thread)> {
        let Self::Open(view) = self else { return None };
        Some((store.latest(view.key())?, store.thread(view.key())?))
    }

    pub(super) async fn select(host: &Arc<Engine>, session: Option<&str>) -> Self {
        match session {
            None => Self::Latest,
            Some("") => Self::New,
            Some(key) => match host.subscribe(key).await {
                Ok(view) => Self::Open(view),
                Err(_) => Self::Unavailable,
            },
        }
    }
}
