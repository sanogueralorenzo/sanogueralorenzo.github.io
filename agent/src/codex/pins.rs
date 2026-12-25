use super::{Codex, rpc::Page};
use crate::turn::Session;
use anyhow::{Context, Result, bail, ensure};
use serde::Deserialize;
use serde_json::{Value, json};
use std::sync::Arc;

#[derive(Deserialize)]
struct Section {
    id: String,
    name: String,
}

impl Codex {
    async fn pinned_section(self: &Arc<Self>) -> Result<String> {
        let mut cursor = None::<String>;
        loop {
            let page: Page<Section> = self
                .request("threadSection/list", json!({"cursor":cursor}))
                .await?;
            if let Some(section) = page.data.into_iter().find(|s| s.name == "Pinned") {
                return Ok(section.id);
            }
            cursor = page.next_cursor.filter(|c| !c.is_empty());
            if cursor.is_none() {
                bail!("Codex has no Pinned section.");
            }
        }
    }

    pub async fn pins(self: &Arc<Self>) -> Result<Vec<Session>> {
        let section = self.pinned_section().await?;
        let mut cursor = None;
        let mut pins = vec![];
        loop {
            let (page, next) = self
                .sessions(cursor.as_deref(), 100, Some(&section))
                .await?;
            pins.extend(page);
            cursor = next.filter(|c| !c.is_empty());
            if cursor.is_none() {
                return Ok(pins);
            }
        }
    }

    pub async fn pin(self: &Arc<Self>, id: &str, add: bool) -> Result<()> {
        let section = self.pinned_section().await?;
        let reply: Value = self
            .request("thread/read", json!({"threadId":id,"includeTurns":false}))
            .await?;
        let current = reply["thread"]
            .get("section")
            .context("Codex did not return a thread section.")?;
        let pinned = current["id"] == section;
        if pinned == add {
            return Ok(());
        }
        ensure!(
            pinned || current.is_null(),
            "This thread belongs to another Codex section. Move it in Codex first."
        );
        self.execute(
            "thread/section/move",
            json!({"threadId":id,"sectionId":add.then_some(section)}),
        )
        .await
    }
}
