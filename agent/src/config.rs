use anyhow::{Context, Result, ensure};
use indexmap::IndexMap;
use serde::{Deserialize, Serialize};

use std::{
    collections::HashSet,
    env, fs,
    path::{Path, PathBuf},
};

#[derive(Default, Deserialize)]
#[serde(default, rename_all = "camelCase")]
struct Settings {
    commands: IndexMap<String, String>,
    default_command: Option<String>,
    default_project: Option<String>,
    projects: IndexMap<String, String>,
    instances: IndexMap<String, IndexMap<String, String>>,
}

pub struct Provider {
    pub home: PathBuf,
    pub codex: bool,
}

#[derive(Serialize)]
pub struct Destinations<'a> {
    providers: Vec<&'a String>,
    projects: Vec<&'a str>,
    provider: &'a str,
    project: &'a str,
}

#[derive(Clone, Deserialize, Serialize)]
pub struct Route {
    provider: String,
    project: String,
}

pub struct Config {
    pub home: PathBuf,
    pub providers: IndexMap<String, Provider>,
    pub default: String,
    pub folder: PathBuf,
    projects: IndexMap<String, PathBuf>,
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

impl Config {
    pub fn load(home: PathBuf, isolated: bool) -> Result<Self> {
        let file = home.join(".agent/config.json");
        let cfg: Settings = match fs::read(&file) {
            Ok(bytes) => serde_json::from_slice(&bytes).context("Invalid config.json")?,
            Err(e) if e.kind() == std::io::ErrorKind::NotFound => Settings::default(),
            Err(e) => return Err(e.into()),
        };
        let mut projects = IndexMap::new();
        for (name, folder) in cfg.projects {
            ensure!(
                projects
                    .insert(alias(&name)?, path(&home, &folder)?)
                    .is_none(),
                "Duplicate project: {name}"
            );
        }
        let folder = match cfg.default_project {
            Some(label) => projects
                .get(&alias(&label)?)
                .cloned()
                .context("Unknown defaultProject in config.json")?,
            None => home.clone(),
        };
        let mut commands = IndexMap::new();
        for (label, agent) in cfg.commands {
            ensure!(
                matches!(agent.as_str(), "codex" | "claude"),
                "Unknown agent: {agent}"
            );
            ensure!(
                (1..=40).contains(&label.len()) && label.bytes().all(|b| b.is_ascii_graphic()),
                "Invalid command: {label}"
            );
            ensure!(
                commands
                    .insert(label.to_ascii_lowercase(), agent.clone())
                    .is_none(),
                "Duplicate command: {label}"
            );
        }
        let resolve = |label: &str| {
            commands
                .get(&label.to_ascii_lowercase())
                .cloned()
                .context("Unknown defaultCommand in config.json")
        };
        let default = cfg
            .default_command
            .as_deref()
            .map(resolve)
            .transpose()?
            .unwrap_or_else(|| "codex".into());
        let mut providers = IndexMap::new();
        let mut known = HashSet::new();
        for agent in ["codex", "claude"] {
            let folder = provider_home(&home, agent, isolated);
            if let Ok(real) = folder.canonicalize() {
                known.insert(real);
            }
            providers.insert(
                agent.to_owned(),
                Provider {
                    home: folder,
                    codex: agent == "codex",
                },
            );
        }
        let base_commands = commands.clone();
        for (label, mut homes) in cfg.instances {
            let name = alias(&label)?;
            homes.shift_remove("defaultCommand");
            for (agent, value) in homes {
                ensure!(
                    matches!(agent.as_str(), "codex" | "claude"),
                    "Unknown agent: {agent}"
                );
                let folder = path(&home, &value)?;
                if !folder.is_dir() {
                    continue;
                }
                let folder = folder.canonicalize()?;
                ensure!(
                    known.insert(folder.clone()),
                    "Duplicate CLI home for {label}"
                );
                let provider = format!("{agent}-{name}");
                for (command, base) in &base_commands {
                    if base != &agent {
                        continue;
                    }
                    let label = format!("{command}-{name}");
                    ensure!(
                        commands.insert(label.clone(), provider.clone()).is_none(),
                        "Duplicate command: {label}"
                    );
                }
                providers.insert(
                    provider,
                    Provider {
                        home: folder,
                        codex: agent == "codex",
                    },
                );
            }
        }
        Ok(Self {
            home,
            providers,
            default,
            folder,
            projects,
            commands,
        })
    }

    pub fn destination<'a>(&'a self, key: &'a str) -> (&'a str, &'a Path) {
        let name = key
            .split_once(':')
            .map_or(self.default.as_str(), |(name, _)| name);
        (name, &self.folder)
    }

    pub fn destinations(&self) -> Destinations<'_> {
        let projects = self
            .projects
            .keys()
            .map(String::as_str)
            .chain(["~"])
            .collect::<Vec<_>>();
        let project = self
            .projects
            .iter()
            .find(|(_, path)| **path == self.folder)
            .map_or("~", |(name, _)| name.as_str());
        Destinations {
            providers: self.providers.keys().collect(),
            projects,
            provider: &self.default,
            project,
        }
    }

    pub fn resolve(&self, route: &Route) -> Result<(&str, &Path)> {
        let (provider, _) = self
            .providers
            .get_key_value(&route.provider)
            .context("Select an available provider.")?;
        let folder = if route.project == "~" {
            &self.home
        } else {
            self.projects
                .get(&route.project)
                .context("Select an available project.")?
        };
        Ok((provider, folder))
    }

    pub fn shortcut<'a>(&self, text: &'a str) -> Option<(Route, &'a str)> {
        let (command, rest) = text.trim().split_once(char::is_whitespace)?;
        let provider = self.commands.get(&command.to_ascii_lowercase())?;
        let rest = rest.trim_start();
        let (project, prompt) = rest.split_once(char::is_whitespace).unwrap_or((rest, ""));
        let project = project.to_ascii_lowercase();
        self.projects.contains_key(&project).then(|| {
            (
                Route {
                    provider: provider.clone(),
                    project,
                },
                prompt.trim_start(),
            )
        })
    }

    pub fn project_label<'a>(&'a self, cwd: &'a str) -> (&'a str, bool) {
        let path = Path::new(cwd);
        if let Some((name, _)) = self
            .projects
            .iter()
            .filter(|(_, folder)| path.starts_with(folder))
            .max_by_key(|(_, folder)| folder.components().count())
        {
            return (name, true);
        }
        let folder = if path == self.home {
            "~"
        } else {
            path.file_name().and_then(|s| s.to_str()).unwrap_or(cwd)
        };
        (folder, false)
    }
}
