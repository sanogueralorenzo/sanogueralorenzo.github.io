use crate::Engine;
use anyhow::{Result, ensure};
use serde::Deserialize;
use serde_json::{Map, Value};
use std::{io::Write, path::Path};

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
pub enum DefaultChange {
    Provider(String),
    Project(String),
}

impl Engine {
    pub fn defaults(&self) -> Result<(&str, &Path)> {
        self.config.resolve(&self.store.lock().defaults)
    }

    pub fn set_default(&self, change: DefaultChange) -> Result<()> {
        let _guard = self.storage.lock()?;
        let mut route = self.store.lock().defaults.clone();
        let mut settings: Map<String, Value> = self.storage.read("config.json")?;
        match change {
            DefaultChange::Provider(provider) => {
                let commands = &self.config.commands;
                let command = commands
                    .iter()
                    .find(|(_, id)| **id == provider)
                    .map_or(&provider, |(name, _)| name);
                ensure!(
                    commands.get(command).is_none_or(|id| id == &provider),
                    "Conflicting provider shortcut."
                );
                settings.insert("defaultCommand".into(), command.as_str().into());
                route.provider = provider;
            }
            DefaultChange::Project(project) => {
                if project == "~" {
                    settings.shift_remove("defaultProject");
                } else {
                    settings.insert("defaultProject".into(), project.as_str().into());
                }
                route.project = project;
            }
        }
        self.config.resolve(&route)?;
        let mut file = tempfile::NamedTempFile::new_in(&self.storage.dir)?;
        serde_json::to_writer_pretty(&mut file, &settings)?;
        writeln!(file)?;
        file.persist(self.storage.dir.join("config.json"))?;
        let mut store = self.store.lock();
        store.defaults = route;
        store.defaults_changed = store.signal();
        Ok(())
    }
}
