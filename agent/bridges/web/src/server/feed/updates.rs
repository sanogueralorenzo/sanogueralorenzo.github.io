use super::{
    Shortcut,
    message::{Message, Progress},
    projects::{Destinations, destinations},
    shortcuts,
    timeline::{Timeline, Window, latest_session, ordered},
    viewing::View,
};
use crate::server::{Host, selection::Selection};
use agent_engine::{Exchange, Goal, PAGE, Queued, State, Store};
use anyhow::Result;
use futures_util::Stream;
use serde::Serialize;
use std::{sync::Arc, time::Duration};
use tokio::time::interval;

#[derive(PartialEq, Serialize)]
struct Recent {
    id: String,
    session: String,
    created: u64,
    state: State,
    unread: Option<String>,
}

#[derive(Default)]
struct Cursor {
    window: Window,
    suggestions: u64,
    since: u64,
    recent: Vec<Recent>,
    active: bool,
    problem: Option<String>,
}

fn recent_chats(store: &Store, rows: &[&Exchange]) -> Vec<Recent> {
    rows.iter()
        .enumerate()
        .filter_map(|(index, row)| {
            let thread = store.thread(&row.key)?;
            let unread = &thread.session.unread;
            (index < PAGE || row.active() || thread.watching() || unread.is_some()).then(|| {
                Recent {
                    id: row.id.clone(),
                    session: row.key.clone(),
                    created: row.created,
                    state: row.status(Some(thread)),
                    unread: unread.clone(),
                }
            })
        })
        .collect()
}

#[derive(Serialize)]
struct Activity<'a> {
    suggestions: u64,
    goal: Option<&'a Goal>,
    queue: Option<&'a [Queued]>,
}

#[derive(Serialize)]
struct Update<'a> {
    active: bool,
    problem: Option<&'a str>,
    #[serde(skip_serializing_if = "Option::is_none")]
    computer: Option<&'a str>,
    #[serde(rename = "pageSize", skip_serializing_if = "Option::is_none")]
    page_size: Option<usize>,
    #[serde(skip_serializing_if = "Option::is_none")]
    destinations: Option<Destinations<'a>>,
    #[serde(skip_serializing_if = "Option::is_none")]
    recent: Option<&'a [Recent]>,
    #[serde(skip_serializing_if = "Option::is_none")]
    pins: Option<Vec<Shortcut>>,
    #[serde(skip_serializing_if = "Option::is_none")]
    timeline: Option<Timeline<'a>>,
    #[serde(skip_serializing_if = "Option::is_none")]
    current: Option<Message<'a>>,
    #[serde(skip_serializing_if = "Option::is_none")]
    progress: Option<Progress<'a>>,
    #[serde(skip_serializing_if = "Option::is_none")]
    activity: Option<Activity<'a>>,
}

impl Cursor {
    fn update(
        &mut self,
        store: &Store,
        view: &View,
        host: &Host,
        suggestions: u64,
    ) -> Result<Option<String>> {
        let since = self.since;
        let initial = since == 0;
        let previous_active = self.active;
        let mut recent = None;
        let sessions = (initial || store.summary_revision() > since).then(|| ordered(store));
        if let Some(sessions) = &sessions {
            let rows = recent_chats(store, sessions);
            if initial || self.recent != rows {
                self.recent = rows;
                recent = Some(self.recent.as_slice());
            }
            self.active = store.active();
        }
        let problem = match view {
            View::Unavailable => Some("Could not open this chat. Select it again to retry."),
            _ => store.history_error(),
        };
        let destinations = store
            .defaults
            .as_ref()
            .filter(|_| since < store.defaults_changed)
            .map(|route| destinations(&host.engine.config, route));
        let pins = (since < store.pins_changed).then(|| shortcuts(store, &host.engine.config));
        let selected = view.selected(store);
        let current = selected
            .filter(|(row, _)| initial || row.revision > since)
            .map(|(row, thread)| {
                Message::new(
                    row,
                    &host.engine.config,
                    &thread.session,
                    Some(thread),
                    since,
                )
            });
        let progress = selected
            .filter(|_| current.is_none())
            .and_then(|(row, thread)| Progress::since(row, thread, since));
        let activity = selected
            .filter(|(_, thread)| {
                current.is_some()
                    || thread.activity_revision > since
                    || self.suggestions != suggestions
            })
            .map(|(row, thread)| Activity {
                suggestions: if suggestions != 0 && agent_plugins::can_suggest(row, thread) {
                    suggestions
                } else {
                    0
                },
                goal: thread.goal.as_ref().filter(|g| g.status != "complete"),
                queue: thread.turn.as_ref().and_then(|t| t.queue.as_deref()),
            });
        let timeline = self.window.update(
            store,
            &host.engine.config,
            since,
            selected.map(|(row, _)| row.id.as_str()),
            sessions,
        );
        self.since = store.version;
        self.suggestions = suggestions;
        if self.active == previous_active
            && self.problem.as_deref() == problem
            && recent.is_none()
            && pins.is_none()
            && destinations.is_none()
            && timeline.is_none()
            && current.is_none()
            && activity.is_none()
            && progress.is_none()
        {
            return Ok(None);
        }
        self.problem = problem.map(str::to_owned);
        let data = Update {
            active: self.active,
            problem,
            recent,
            pins,
            timeline,
            current,
            progress,
            activity,
            computer: initial.then_some(&host.computer),
            page_size: initial.then_some(PAGE),
            destinations,
        };
        let mut line = serde_json::to_string(&data)?;
        line.push('\n');
        Ok(Some(line))
    }
}

impl Host {
    pub fn updates(
        self: Arc<Self>,
        session: Option<String>,
        select: bool,
    ) -> impl Stream<Item = Result<String>> + Send + 'static {
        let mut changes = self.engine.changes();
        let mut plugins = self.plugins.changes();
        let mut selections = self.selections.subscribe();
        let choice = session
            .clone()
            .filter(|s| select && !s.is_empty())
            .map(Selection::new);
        async_stream::try_stream! {
            let _history = self.engine.watch_history();
            self.engine.recent().await;
            let latest = selections.borrow().clone();
            let shared = (!latest.session.is_empty()).then_some(latest.session.as_str());
            let mut view = View::select(&self.engine, session.as_deref().or(shared)).await;
            if session.is_none() && matches!(view, View::Unavailable) {
                view = View::Latest;
            }
            if let Some(choice) = choice {
                if matches!(view, View::Open(_)) {
                    self.selections.publish(choice);
                }
            } else if let Some(key) = session.as_ref().filter(|key| !key.is_empty()) {
                if shared.is_none() && matches!(view, View::Open(_)) && !selections.has_changed()? {
                    self.selections.publish(Selection::new(key.clone()));
                } else {
                    selections.mark_changed();
                }
            }
            let mut cursor = Cursor::default();
            let mut heartbeat = interval(Duration::from_secs(45));
            let mut flush_pending = false;
            loop {
                changes.borrow_and_update();
                if matches!(view, View::Latest) && let Some(key) = self.engine.read(latest_session) {
                    let choice = Selection::new(key);
                    view = View::select(&self.engine, Some(&choice.session)).await;
                    if matches!(view, View::Open(_)) && !selections.has_changed()? {
                        self.selections.publish(choice);
                    }
                }
                let suggestions = plugins.borrow_and_update().suggestion_version();
                let update = self.engine.read(|store| cursor.update(store, &view, &self, suggestions));
                if let Some(data) = update? {
                    yield data;
                    flush_pending = true;
                    heartbeat.reset_after(Duration::from_millis(50));
                }
                tokio::select! {
                    result = selections.changed() => {
                        if result.is_err() { return; }
                        let selection = selections.borrow_and_update().clone();
                        let selected = match &view {
                            View::Open(sub) => Some(sub.key()),
                            _ => session.as_deref(),
                        };
                        if !selection.session.is_empty() && selected != Some(selection.session.as_str()) {
                            yield format!("{}\n", serde_json::json!({ "selection": selection.session }));
                        }
                    }
                    result = plugins.changed() => if result.is_err() { return; },
                    result = changes.changed() => if result.is_err() { return; },
                    _ = heartbeat.tick(), if flush_pending || cursor.active => {
                        flush_pending = false;
                        yield "\n".into();
                    }
                }
            }
        }
    }
}
