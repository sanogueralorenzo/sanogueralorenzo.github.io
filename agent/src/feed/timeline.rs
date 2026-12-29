use super::{
    Feed, PAGE, Row,
    message::{Message, Progress},
};
use crate::{Config, sessions::Store};
use serde::Serialize;

#[derive(Serialize)]
pub(super) struct Timeline<'a> {
    #[serde(skip_serializing_if = "Option::is_none")]
    ids: Option<&'a [String]>,
    rows: Vec<Message<'a>>,
    progress: Vec<Progress<'a>>,
}

impl Feed {
    pub(super) fn has_earlier(&self, row: &Row) -> bool {
        row.previous.is_some()
            || self.cursors.contains_key(&row.key)
            || self
                .rows
                .values()
                .rev()
                .any(|r| r.key == row.key && r.id != row.id)
    }

    pub(super) fn timeline(&self) -> Vec<&Row> {
        let (mut active, mut finished): (Vec<_>, Vec<_>) =
            self.rows.values().partition(|row| row.active());
        let order = |row: &&Row| std::cmp::Reverse((row.completed, row.seq));
        if finished.len() > PAGE {
            finished.select_nth_unstable_by_key(PAGE, order);
            finished.truncate(PAGE);
        }
        finished.sort_unstable_by_key(order);
        finished.append(&mut active);
        finished
    }
}

#[derive(Default)]
pub(super) struct Window(Vec<String>);

impl Window {
    pub(super) fn update<'a>(
        &'a mut self,
        store: &'a Store,
        config: &'a Config,
        since: u64,
        current: Option<&str>,
    ) -> Option<Timeline<'a>> {
        let feed = &store.feed;
        let mut rows = Vec::new();
        let mut progress = Vec::new();
        let previous = if since == 0 || feed.summary_revision > since {
            let mut turns = feed.timeline();
            if let Some(id) = current
                && !turns.iter().any(|row| row.id == id)
            {
                turns.push(&feed.rows[id]);
            }
            let ids = turns.iter().map(|row| &row.id);
            (since == 0 || !self.0.iter().eq(ids.clone()))
                .then(|| std::mem::replace(&mut self.0, ids.cloned().collect()))
        } else {
            None
        };
        for id in &self.0 {
            if current == Some(id.as_str()) {
                continue;
            }
            let row = &feed.rows[id];
            let latest = feed.latest.get(&row.key) == Some(id);
            let thread = &store.threads[&row.key];
            if row.revision > since || previous.as_ref().is_some_and(|old| !old.contains(id)) {
                let earlier =
                    latest && (row.active() || thread.needs_sync()) && feed.has_earlier(row);
                rows.push(row.view(
                    config,
                    &thread.session,
                    latest.then_some(thread),
                    earlier,
                    0,
                ));
            } else if latest {
                progress.extend(Progress::since(row, thread, since));
            }
        }
        (previous.is_some() || !rows.is_empty() || !progress.is_empty()).then_some(Timeline {
            ids: previous.map(|_| self.0.as_slice()),
            rows,
            progress,
        })
    }
}
