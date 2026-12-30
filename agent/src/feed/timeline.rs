use super::{Feed, PAGE, Row, State};
use crate::{
    Config,
    sessions::Store,
    turn::{Session, Thread},
};
use serde::Serialize;

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub(super) struct Card<'a> {
    id: Option<&'a str>,
    session: &'a str,
    title: &'a str,
    answer: &'a str,
    #[serde(skip_serializing_if = "Option::is_none")]
    progress: Option<&'a str>,
    project: &'a str,
    configured_project: bool,
    unread: Option<&'a str>,
    state: State,
    turn: Option<&'a str>,
    can_stop: bool,
    created: u64,
    completed: Option<u64>,
}

impl<'a> Card<'a> {
    pub(super) fn title(config: &'a Config, session: &'a Session) -> Self {
        let (project, configured_project) = config.project_label(&session.cwd);
        Self {
            id: None,
            session: &session.key,
            title: &session.title,
            answer: "",
            progress: None,
            project,
            configured_project,
            unread: None,
            state: State::Ready,
            turn: None,
            can_stop: false,
            created: session.updated,
            completed: Some(session.updated),
        }
    }

    pub(super) fn new(config: &'a Config, row: &'a Row, thread: &'a Thread) -> Self {
        let turn = thread.turn.as_ref().filter(|turn| turn.can_stop());
        let (project, configured_project) = config.project_label(&row.cwd);
        Self {
            id: Some(&row.id),
            session: &row.key,
            title: &thread.session.title,
            answer: if row.state == State::Ready {
                &thread.reply_preview
            } else {
                ""
            },
            project,
            configured_project,
            unread: thread.session.unread.as_deref(),
            state: row.display_state(Some(thread)),
            progress: thread
                .turn
                .as_ref()
                .filter(|t| t.busy)
                .and_then(|t| t.progress.last())
                .map(|text| &text[..text.floor_char_boundary(512)]),
            turn: turn.map(|t| t.id.as_str()),
            can_stop: turn.is_some(),
            created: row.created,
            completed: row.completed,
        }
    }
}

#[derive(Serialize)]
pub(super) struct Timeline<'a> {
    #[serde(skip_serializing_if = "Option::is_none")]
    ids: Option<&'a [String]>,
    #[serde(skip_serializing_if = "Vec::is_empty")]
    displaced: Vec<&'a str>,
    rows: Vec<Card<'a>>,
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
            self.recent().partition(|row| row.active());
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
            let thread = &store.threads[&row.key];
            if row.revision > since
                || thread.progress_revision > since
                || previous.as_ref().is_some_and(|old| !old.contains(id))
            {
                rows.push(Card::new(config, row, thread));
            }
        }
        (previous.is_some() || !rows.is_empty()).then_some(Timeline {
            displaced: previous
                .iter()
                .flatten()
                .filter(|id| !self.0.contains(id))
                .filter_map(|id| feed.rows.get(id))
                .filter(|row| feed.latest.get(&row.key) == Some(&row.id))
                .map(|row| row.key.as_str())
                .collect(),
            ids: previous.map(|_| self.0.as_slice()),
            rows,
        })
    }
}
