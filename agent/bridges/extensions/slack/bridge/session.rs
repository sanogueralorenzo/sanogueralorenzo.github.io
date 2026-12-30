use super::RECENT;
use crate::agent::Command;
use std::{
    collections::{HashMap, VecDeque},
    path::PathBuf,
};

pub struct Session {
    pub command: Command,
    pub workspace: PathBuf,
    pub session_id: String,
    pub context_ts: Option<String>,
    pub answered: bool,
}

pub struct ReplyReceipt {
    pub session: String,
    pub author: Option<&'static str>,
}

#[derive(Default)]
pub struct Sessions {
    threads: HashMap<String, Vec<Session>>,
    replies: VecDeque<(String, String, ReplyReceipt)>,
}

impl Sessions {
    pub fn for_thread(&self, thread: &str) -> &[Session] {
        self.threads
            .get(thread)
            .map(Vec::as_slice)
            .unwrap_or_default()
    }

    pub fn save(&mut self, thread: &str, session: Session) {
        let sessions = self.threads.entry(thread.to_owned()).or_default();
        sessions.retain(|s| s.command != session.command || s.workspace != session.workspace);
        sessions.push(session);
    }

    pub fn delivered(&mut self, thread: &str, ts: &str, receipt: ReplyReceipt) {
        self.replies
            .push_back((thread.to_owned(), ts.to_owned(), receipt));
        if self.replies.len() > RECENT {
            self.replies.pop_front();
        }
    }

    pub fn receipts(&self, thread: &str) -> HashMap<&str, &ReplyReceipt> {
        self.replies
            .iter()
            .filter(|(key, _, _)| key == thread)
            .map(|(_, ts, receipt)| (ts.as_str(), receipt))
            .collect()
    }
}
