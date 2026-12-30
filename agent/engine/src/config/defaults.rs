use super::Settings;
use crate::Engine;
use anyhow::{Context, Result};
use serde::Deserialize;
use std::{io::Write, path::Path};

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
pub enum DefaultChange {
    Provider(String),
    Project(String),
}

impl Engine {
    pub fn defaults(&self) -> Result<(&str, &Path)> {
        self.config.resolve(
            self.store
                .lock()
                .defaults
                .as_ref()
                .context("Choose a destination.")?,
        )
    }

    pub fn set_default(&self, change: DefaultChange) -> Result<()> {
        let _guard = self.storage.lock()?;
        let mut route = self
            .store
            .lock()
            .defaults
            .clone()
            .context("Choose a destination.")?;
        let mut settings = Settings::read(&self.config.home)?;
        match change {
            DefaultChange::Provider(provider) => {
                settings.default_command = self
                    .config
                    .commands
                    .iter()
                    .find_map(|(name, id)| (id == &provider).then(|| name.clone()))
                    .context("Declare a command for this provider in config.json")?;
                route.provider = provider;
            }
            DefaultChange::Project(project) => {
                settings.default_project = project.clone();
                route.project = project;
            }
        }
        self.config.resolve(&route)?;
        let mut file = tempfile::NamedTempFile::new_in(&self.storage.dir)?;
        serde_json::to_writer_pretty(&mut file, &settings)?;
        writeln!(file)?;
        file.persist(self.storage.dir.join("config.json"))?;
        let mut store = self.store.lock();
        store.defaults = Some(route);
        store.defaults_changed = store.signal();
        Ok(())
    }
}
