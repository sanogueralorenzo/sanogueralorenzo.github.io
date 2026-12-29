use crate::{Host, claude};
use futures_util::future::join_all;
use serde::Serialize;
use std::collections::HashMap;

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
struct DirectoryEntry {
    key: String,
    title: String,
    project: String,
    configured_project: bool,
    updated: u64,
    unread: Option<String>,
}

#[derive(Serialize)]
pub struct Directory {
    items: Vec<DirectoryEntry>,
    incomplete: bool,
}

impl Host {
    pub async fn directory(&self, since: u64, archived: bool) -> Directory {
        let lists = join_all(
            self.config
                .providers
                .iter()
                .map(|(name, config)| async move {
                    if let Some(api) = self.codex.get(name) {
                        api.directory(None, since, archived).await
                    } else {
                        let mut catalog = self.pin_sync.lock().await;
                        claude::directory(name, &config.home, &mut catalog, since, archived).await
                    }
                }),
        )
        .await;
        let incomplete = lists.iter().any(Result::is_err);
        let mut sessions: HashMap<_, _> = lists
            .into_iter()
            .flatten()
            .flatten()
            .map(|s| (s.key.clone(), s))
            .collect();
        if !archived {
            let store = self.store.lock();
            for row in store.feed.recent() {
                let session = &store.threads[&row.key].session;
                if (row.created >= since || row.active() || session.unread.is_some())
                    && !sessions.contains_key(&row.key)
                {
                    sessions.insert(row.key.clone(), session.clone());
                }
            }
        }
        let items = sessions
            .into_values()
            .map(|s| {
                let (project, configured_project) = self.config.project_label(&s.cwd);
                DirectoryEntry {
                    key: s.key,
                    title: s.title,
                    project: project.into(),
                    configured_project,
                    updated: s.updated,
                    unread: s.unread,
                }
            })
            .collect();
        Directory { items, incomplete }
    }
}
