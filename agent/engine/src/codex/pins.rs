use super::{Codex, rpc::Page};
use crate::turn::Session;
use anyhow::{Result, bail, ensure};
use serde::Deserialize;
use serde_json::json;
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
        self.directory(Some(&section), 0, false).await
    }

    pub async fn pin(self: &Arc<Self>, id: &str, add: bool) -> Result<()> {
        let section = self.pinned_section().await?;
        #[derive(Deserialize)]
        struct Membership {
            #[serde(deserialize_with = "Deserialize::deserialize")]
            section: Option<SectionId>,
        }
        #[derive(Deserialize)]
        struct SectionId {
            id: String,
        }
        let current: Membership = self.thread(id).await?;
        let pinned = current.section.as_ref().is_some_and(|s| s.id == section);
        if pinned == add {
            return Ok(());
        }
        ensure!(
            pinned || current.section.is_none(),
            "This thread belongs to another Codex section. Move it in Codex first."
        );
        self.execute(
            "thread/section/move",
            json!({"threadId":id,"sectionId":add.then_some(section)}),
        )
        .await
    }
}
