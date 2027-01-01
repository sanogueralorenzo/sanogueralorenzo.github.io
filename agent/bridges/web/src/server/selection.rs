use std::time::Instant;
use tokio::sync::watch;

#[derive(Clone)]
pub(super) struct Selection {
    pub session: String,
    at: Instant,
}

impl Selection {
    pub fn new(session: String) -> Self {
        Self {
            session,
            at: Instant::now(),
        }
    }
}

pub(super) struct Selections(watch::Sender<Selection>);

impl Default for Selections {
    fn default() -> Self {
        Self(watch::Sender::new(Selection::new(String::new())))
    }
}

impl Selections {
    pub fn subscribe(&self) -> watch::Receiver<Selection> {
        self.0.subscribe()
    }

    pub fn publish(&self, selection: Selection) {
        self.0.send_if_modified(|current| {
            if selection.at <= current.at {
                return false;
            }
            *current = selection;
            true
        });
    }

    pub fn archived(&self, key: &str) {
        self.0.send_if_modified(|current| {
            if current.session != key {
                return false;
            }
            *current = Selection::new(String::new());
            true
        });
    }
}
