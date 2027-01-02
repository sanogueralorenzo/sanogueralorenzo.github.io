use super::{message::Approval, projects::project_label};
use agent_engine::{Config, Exchange, PAGE, Session, State, Store, Thread};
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
    #[serde(skip_serializing_if = "Option::is_none")]
    progress_count: Option<usize>,
    #[serde(skip_serializing_if = "Option::is_none")]
    approval: Option<Approval<'a>>,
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
        let (project, configured_project) = project_label(config, &session.cwd);
        Self {
            id: None,
            session: &session.key,
            title: &session.title,
            answer: "",
            progress: None,
            progress_count: None,
            approval: None,
            project,
            configured_project,
            unread: session.unread.as_deref(),
            state: State::Ready,
            turn: None,
            can_stop: false,
            created: session.updated,
            completed: Some(session.updated),
        }
    }

    pub(super) fn new(config: &'a Config, row: &'a Exchange, thread: &'a Thread) -> Self {
        let active = thread.turn.as_ref().filter(|turn| turn.busy);
        let turn = active.filter(|turn| turn.can_stop());
        let (project, configured_project) = project_label(config, &row.cwd);
        Self {
            id: Some(&row.id),
            session: &row.key,
            title: &thread.session.title,
            answer: if row.state == State::Ready
                && (thread.session.unread.is_some() || row.key.starts_with("claude"))
            {
                &thread.reply_preview
            } else {
                ""
            },
            project,
            configured_project,
            unread: thread.session.unread.as_deref(),
            state: row.status(Some(thread)),
            approval: Approval::pending(thread.turn.as_ref()),
            progress_count: active.map(|turn| turn.progress_count()),
            progress: active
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

fn activity(row: &Exchange) -> (u64, u64) {
    let updated = if row.state == State::Ready {
        row.completed.unwrap_or(row.created)
    } else {
        row.created
    };
    (updated, row.seq)
}

pub(super) fn latest_session(store: &Store) -> Option<String> {
    store
        .recent()
        .max_by_key(|row| activity(row))
        .map(|row| row.key.clone())
}

pub(super) fn ordered(store: &Store) -> Vec<&Exchange> {
    let mut rows: Vec<_> = store.recent().collect();
    rows.sort_unstable_by_key(|row| std::cmp::Reverse(activity(row)));
    rows
}

pub(super) fn timeline(mut rows: Vec<&Exchange>) -> Vec<&Exchange> {
    let mut finished = 0;
    rows.retain(|row| {
        if row.active() {
            return true;
        }
        finished += 1;
        finished <= PAGE
    });
    rows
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
        recent: Option<Vec<&'a Exchange>>,
    ) -> Option<Timeline<'a>> {
        let mut rows = Vec::new();
        let previous = if let Some(recent) = recent {
            let mut turns = timeline(recent);
            if let Some(id) = current
                && !turns.iter().any(|row| row.id == id)
            {
                turns.push(store.exchange(id)?);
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
            let row = store.exchange(id)?;
            let thread = store.thread(&row.key)?;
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
                .filter_map(|id| store.exchange(id))
                .filter(|row| {
                    store
                        .latest(&row.key)
                        .is_some_and(|latest| latest.id == row.id)
                })
                .map(|row| row.key.as_str())
                .collect(),
            ids: previous.map(|_| self.0.as_slice()),
            rows,
        })
    }
}
