use std::{
    collections::HashSet,
    sync::{Arc, Mutex},
};

pub type SharedSession = Arc<Mutex<Session>>;

#[derive(Default)]
pub struct Session {
    pub id: Option<String>,
    pub last_thread: Option<u64>,
    pub seen: HashSet<(u64, u64)>,
    pub handled: HashSet<(u64, i64)>,
}

impl Session {
    pub fn record(&mut self, thread: u64, comment: i64, context: Vec<u64>, id: Option<&str>) {
        self.handled.insert((thread, comment));
        if let Some(id) = id {
            self.id = Some(id.to_owned());
            self.last_thread = Some(thread);
            self.seen.extend(context.into_iter().map(|c| (thread, c)));
            if comment > 0 {
                self.seen.insert((thread, comment as u64));
            }
        }
    }
}
