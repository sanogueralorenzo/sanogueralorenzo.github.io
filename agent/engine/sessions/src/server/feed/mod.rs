mod projects;
use projects::project_label;
mod directory;
mod message;
mod timeline;
mod updates;
mod viewing;
use crate::server::Host;
use agent_engine::{Config, Store, Summary};
use anyhow::Result;
use axum::{
    Json,
    response::{IntoResponse, Response},
};
use message::Message;
use serde::Serialize;
use timeline::{Card, timeline};

#[derive(Serialize)]
pub struct Shortcut {
    key: String,
    title: String,
    updated: u64,
    unread: Option<String>,
    project: String,
}

pub fn shortcuts(store: &Store, config: &Config) -> Vec<Shortcut> {
    store
        .pins()
        .map(|pin| Shortcut {
            key: pin.key.clone(),
            title: pin.title.clone(),
            updated: pin.updated,
            unread: pin.unread.clone(),
            project: project_label(config, &pin.cwd).0.into(),
        })
        .collect()
}

impl Host {
    pub async fn history(&self, before: &str, limit: Option<usize>) -> Result<Response> {
        #[derive(Serialize)]
        struct Page<'a> {
            items: Vec<Message<'a>>,
            more: bool,
        }
        let (rows, more, session) = self.engine.history(before, limit).await?;
        let items = rows
            .iter()
            .map(|row| Message::new(row, &self.engine.config, &session, None, false, 0))
            .collect();
        Ok(Json(Page { items, more }).into_response())
    }

    pub async fn older(&self, before: &str, keys: &[String]) -> Result<Response> {
        #[derive(Serialize)]
        struct Page<'a> {
            items: Vec<Card<'a>>,
            next: Option<String>,
        }
        let exclude = if keys.is_empty() {
            self.engine.read(|store| {
                timeline(store)
                    .into_iter()
                    .map(|row| row.key.clone())
                    .collect()
            })
        } else {
            Default::default()
        };
        let (rows, next) = self.engine.older(before, keys, exclude).await?;
        let items = rows
            .iter()
            .map(|summary| match summary {
                Summary::Title(session) => Card::title(&self.engine.config, session),
                Summary::Preview(pair) => Card::new(&self.engine.config, &pair.0, &pair.1),
            })
            .collect();
        Ok(Json(Page { items, next }).into_response())
    }
}
