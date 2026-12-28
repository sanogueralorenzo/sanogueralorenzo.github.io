use super::{Feed, PAGE, Row, message::Message};
use crate::{Config, sessions::Store};
use serde::Serialize;

#[derive(Serialize)]
struct Progress<'a> {
    id: &'a str,
    text: Option<&'a String>,
    count: usize,
}

#[derive(Serialize)]
pub(super) struct Timeline<'a> {
    #[serde(skip_serializing_if = "Option::is_none")]
    ids: Option<&'a [String]>,
    rows: Vec<Message<'a>>,
    progress: Vec<Progress<'a>>,
}

impl Feed {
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
        let mut previous = None;
        if since == 0 || feed.summary_revision > since {
            let ids: Vec<_> = feed.timeline().into_iter().map(|r| r.id.clone()).collect();
            if since == 0 || self.0 != ids {
                previous = Some(std::mem::replace(&mut self.0, ids));
            }
        }
        for id in &self.0 {
            let row = &feed.rows[id];
            let latest = feed.latest.get(&row.key) == Some(id);
            let thread = &store.threads[&row.key];
            if current == Some(id.as_str()) {
                continue;
            }
            if row.revision > since || previous.as_ref().is_some_and(|old| !old.contains(id)) {
                rows.push(row.view(config, &thread.session, latest.then_some(thread), false, 0));
            } else if latest
                && thread.progress_revision > since
                && let Some(turn) = thread.turn.as_ref().filter(|t| t.busy)
            {
                progress.push(Progress {
                    id,
                    text: turn.progress.last(),
                    count: turn.progress_count(),
                });
            }
        }
        (previous.is_some() || !rows.is_empty() || !progress.is_empty()).then_some(Timeline {
            ids: previous.map(|_| self.0.as_slice()),
            rows,
            progress,
        })
    }
}
