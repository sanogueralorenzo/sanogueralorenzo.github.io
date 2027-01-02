mod defaults;
mod shortcuts;
use anyhow::{Context, Result, ensure};
pub use defaults::DefaultChange;
use indexmap::IndexMap;
use serde::{Deserialize, Serialize};

use std::{
    collections::HashSet,
    env, fs,
    path::{Path, PathBuf},
};

#[derive(Deserialize, Serialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
struct Settings {
    default_command: String,
    #[serde(skip_serializing_if = "Option::is_none")]
    default_voice: Option<String>,
    default_project: String,
    commands: IndexMap<String, Command>,
    projects: IndexMap<String, String>,
}

impl Settings {
    fn read(home: &Path) -> Result<Self> {
        let file = home.join(".agent/config.json");
        let bytes = fs::read(&file).with_context(|| format!("Cannot read {}", file.display()))?;
        serde_json::from_slice(&bytes).context("Invalid config.json")
    }
}

#[derive(Clone, Deserialize, Serialize, Eq, Hash, PartialEq)]
#[serde(deny_unknown_fields)]
pub struct Command {
    pub provider: String,
    #[serde(skip_serializing_if = "Option::is_none")]
    home: Option<String>,
}

pub struct Provider {
    pub home: PathBuf,
    pub codex: bool,
}

#[derive(Clone, Deserialize, Serialize)]
pub struct Route {
    pub provider: String,
    pub project: String,
}

pub struct Config {
    pub home: PathBuf,
    pub providers: IndexMap<String, Provider>,
    pub projects: IndexMap<String, PathBuf>,
    default_voice: Option<String>,
    commands: IndexMap<String, String>,
}

fn path(home: &Path, value: &str) -> Result<PathBuf> {
    let path = Path::new(value);
    let path = if let Ok(rest) = path.strip_prefix("~") {
        home.join(rest)
    } else {
        path.to_owned()
    };
    ensure!(
        path.is_absolute(),
        "Use absolute paths or ~/ in config.json"
    );
    let mut clean = PathBuf::new();
    for part in path.components() {
        if part == std::path::Component::ParentDir {
            clean.pop();
        } else {
            clean.push(part);
        }
    }
    Ok(clean)
}

fn alias(label: &str) -> Result<String> {
    let name = label.to_ascii_lowercase();
    ensure!(
        name.starts_with(|c: char| c.is_ascii_lowercase())
            && name
                .bytes()
                .all(|b| b.is_ascii_alphanumeric() || b == b'-' || b == b'_'),
        "Invalid keyword: {label}"
    );
    Ok(name)
}

pub fn provider_home(home: &Path, agent: &str, isolated: bool) -> PathBuf {
    let var = if agent == "codex" {
        "CODEX_HOME"
    } else {
        "CLAUDE_CONFIG_DIR"
    };
    env::var_os(var)
        .filter(|_| !isolated)
        .map(PathBuf::from)
        .unwrap_or_else(|| home.join(format!(".{agent}")))
}

fn cli_home(folder: PathBuf) -> Result<PathBuf> {
    if !folder.try_exists()? {
        return Ok(folder);
    }
    ensure!(folder.is_dir(), "Invalid CLI home: {}", folder.display());
    Ok(folder.canonicalize()?)
}

impl Config {
    pub(crate) fn load(home: PathBuf, isolated: bool) -> Result<(Self, Route)> {
        let cfg = Settings::read(&home)?;
        let mut projects = IndexMap::new();
        for (name, folder) in cfg.projects {
            ensure!(
                projects
                    .insert(alias(&name)?, path(&home, &folder)?)
                    .is_none(),
                "Duplicate project: {name}"
            );
        }
        let project = cfg.default_project.to_ascii_lowercase();
        ensure!(
            projects.contains_key(&project),
            "Unknown defaultProject in config.json"
        );
        let mut config = Self::from_commands(home, cfg.commands, isolated)?;
        config.projects = projects;
        config.default_voice = cfg.default_voice.map(|name| name.to_ascii_lowercase());
        let provider = config
            .commands
            .get(&cfg.default_command.to_ascii_lowercase())
            .context("Unknown defaultCommand in config.json")?
            .clone();
        Ok((config, Route { provider, project }))
    }

    pub(crate) fn from_commands(
        home: PathBuf,
        entries: impl IntoIterator<Item = (String, Command)>,
        isolated: bool,
    ) -> Result<Self> {
        let mut providers = IndexMap::<String, Provider>::new();
        let mut known = HashSet::new();
        let mut commands = IndexMap::new();
        for (label, command) in entries {
            let name = alias(&label)?;
            let agent = command.provider;
            ensure!(
                matches!(agent.as_str(), "codex" | "claude"),
                "Unknown provider: {agent}"
            );
            let default = provider_home(&home, &agent, isolated);
            let default = default.canonicalize().unwrap_or(default);
            let folder = cli_home(match command.home {
                Some(value) => path(&home, &value)?,
                None => default.clone(),
            })?;
            let provider = if folder == default {
                agent.clone()
            } else {
                let prefix = format!("{agent}-");
                let account = name.strip_prefix(&prefix).unwrap_or(&name);
                format!("{prefix}{account}")
            };
            if let Some(existing) = providers.get(&provider) {
                ensure!(existing.home == folder, "Duplicate provider: {provider}");
            } else {
                ensure!(
                    known.insert(folder.clone()),
                    "Duplicate CLI home for {label}"
                );
                providers.insert(
                    provider.clone(),
                    Provider {
                        home: folder,
                        codex: agent == "codex",
                    },
                );
            }
            ensure!(
                commands.insert(name, provider).is_none(),
                "Duplicate command: {label}"
            );
        }
        Ok(Self {
            home,
            providers,
            commands,
            default_voice: None,
            projects: IndexMap::new(),
        })
    }

    pub(crate) fn command_for(&self, provider: &str) -> Result<&str> {
        self.commands
            .iter()
            .find_map(|(name, id)| (id == provider).then_some(name.as_str()))
            .context("Declare a command for this provider in config.json")
    }

    pub(crate) fn provider(&self, command: &str) -> Result<&str> {
        self.commands
            .get(command)
            .map(String::as_str)
            .context("Unknown command")
    }

    pub fn dictation_provider<'a>(&'a self, caller: &'a str) -> Option<&'a str> {
        let provider = match &self.default_voice {
            Some(command) => self.commands.get(command)?.as_str(),
            None => caller,
        };
        self.providers.get(provider)?.codex.then_some(provider)
    }

    pub fn resolve(&self, route: &Route) -> Result<(&str, &Path)> {
        let (provider, _) = self
            .providers
            .get_key_value(&route.provider)
            .context("Select an available provider.")?;
        let folder = self
            .projects
            .get(&route.project)
            .context("Select an available project.")?;
        Ok((provider, folder))
    }
}
