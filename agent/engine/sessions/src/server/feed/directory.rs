use super::projects::project_label;
use crate::server::Host;
use serde::Serialize;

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
        let (sessions, incomplete) = self.engine.directory(since, archived).await;
        let items = sessions
            .into_iter()
            .map(|s| {
                let (project, configured_project) = project_label(&self.engine.config, &s.cwd);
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
