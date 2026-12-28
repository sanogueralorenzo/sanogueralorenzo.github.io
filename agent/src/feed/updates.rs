use super::timeline::{Timeline, Window};
use super::{PAGE, State, message::Message, viewing::View};
use crate::{
    Config, Host,
    codex::{goals::Goal, messages::Queued},
    config::Destinations,
    pins::Shortcut,
    sessions::Store,
};
use anyhow::Result;
use futures_util::Stream;
use serde::Serialize;
use std::{sync::Arc, time::Duration};
use tokio::time::interval;

#[derive(PartialEq, Serialize)]
struct Preview {
    title: String,
    project: String,
}

#[derive(PartialEq, Serialize)]
struct Recent {
    id: String,
    session: String,
    created: u64,
    state: State,
    unread: Option<String>,
    #[serde(skip_serializing_if = "Option::is_none")]
    preview: Option<Preview>,
}

#[derive(Default)]
struct Cursor {
    window: Option<Window>,
    since: u64,
    recent: Vec<Recent>,
    active: bool,
    problem: Option<String>,
}

impl Store {
    fn recent_chats(&self, config: &Config) -> Vec<Recent> {
        self.feed
            .recent()
            .enumerate()
            .filter_map(|(index, row)| {
                let thread = &self.threads[&row.key];
                let unread = &thread.session.unread;
                (index < PAGE || row.active() || thread.watching() || unread.is_some()).then(|| {
                    Recent {
                        id: row.id.clone(),
                        session: row.key.clone(),
                        created: row.created,
                        state: row.state,
                        unread: unread.clone(),
                        preview: (index < 4).then(|| Preview {
                            title: thread.session.title.clone(),
                            project: config.project_label(&row.cwd).0.into(),
                        }),
                    }
                })
            })
            .collect()
    }
}

#[derive(Serialize)]
struct Progress<'a> {
    text: Option<&'a String>,
    count: usize,
}

#[derive(Serialize)]
struct Activity<'a> {
    goal: Option<&'a Goal>,
    queue: Option<&'a [Queued]>,
}

#[derive(Serialize)]
struct Update<'a> {
    active: bool,
    problem: Option<&'a str>,
    #[serde(skip_serializing_if = "Option::is_none")]
    computer: Option<&'a str>,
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
    fn update(&mut self, store: &Store, view: &View, host: &Host) -> Result<Option<String>> {
        let since = self.since;
        let initial = since == 0;
        let previous_active = self.active;
        let mut recent = None;
        if initial || store.feed.summary_revision > since {
            let rows = store.recent_chats(&host.config);
            if initial || self.recent != rows {
                self.recent = rows;
                recent = Some(self.recent.as_slice());
            }
            self.active = store.threads.values().any(|t| t.watching());
        }
        let problem = match view {
            View::Unavailable => Some("Could not open this chat. Select it again to retry."),
            _ => store.feed.failure.as_deref(),
        };
        let pins = (since < store.pins_changed).then(|| store.shortcuts(&host.config));
        let mut selected = None;
        let mut current = None;
        let mut progress = None;
        let mut activity = None;
        if let View::Open(open) = view
            && let Some(id) = store.feed.latest.get(&open.key)
        {
            selected = Some(id.as_str());
            let row = &store.feed.rows[id];
            let thread = &store.threads[&open.key];
            if initial || row.revision > since {
                let earlier = row.previous.is_some()
                    || store.feed.cursors.contains_key(&open.key)
                    || store
                        .feed
                        .rows
                        .values()
                        .rev()
                        .any(|r| r.key == open.key && r.id != *id);
                current =
                    Some(row.view(&host.config, &thread.session, Some(thread), earlier, since));
            } else if thread.progress_revision > since
                && let Some(turn) = thread.turn.as_ref().filter(|turn| turn.busy)
            {
                progress = Some(Progress {
                    text: turn.progress.last(),
                    count: turn.progress_count(),
                });
            }
            if current.is_some() || thread.activity_revision > since {
                activity = Some(Activity {
                    goal: thread.goal.as_ref().filter(|g| g.status != "complete"),
                    queue: thread.turn.as_ref().and_then(|t| t.queue.as_deref()),
                });
            }
        }
        let timeline = self
            .window
            .as_mut()
            .and_then(|window| window.update(store, &host.config, since, selected));
        self.since = store.version;
        if self.active == previous_active
            && self.problem.as_deref() == problem
            && recent.is_none()
            && pins.is_none()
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
            destinations: initial.then(|| host.config.destinations()),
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
        timeline: bool,
    ) -> impl Stream<Item = Result<String>> + Send + 'static {
        let mut changes = self.store.lock().subscribe();
        async_stream::try_stream! {
            let host = self.clone();
            tokio::spawn(async move { host.refresh_all_pins().await; });
            self.recent().await;
            let mut view = View::select(&self, session.as_deref()).await;
            let mut cursor = Cursor { window: timeline.then(Window::default), ..Cursor::default() };
            let mut heartbeat = interval(Duration::from_secs(45));
            loop {
                changes.borrow_and_update();
                if matches!(view, View::Latest) {
                    let key = {
                        let store = self.store.lock();
                        let feed = &store.feed;
                        if timeline { feed.timeline().into_iter().find(|r| r.state == State::Ready) } else { None }
                            .or_else(|| feed.recent().next()).map(|row| row.key.clone())
                    };
                    view = View::select(&self, key.as_deref()).await;
                }
                let update = { let store = self.store.lock(); cursor.update(&store, &view, &self) };
                if let Some(data) = update? {
                    yield data;
                    heartbeat.reset();
                }
                tokio::select! {
                    result = changes.changed() => if result.is_err() { return; },
                    _ = heartbeat.tick(), if cursor.active => yield "\n".into(),
                }
            }
        }
    }
}
