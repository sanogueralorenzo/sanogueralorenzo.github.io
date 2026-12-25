use anyhow::{Context, Result, ensure};
use indexmap::IndexMap;
use serde::Deserialize;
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
        for (agent, var) in [("codex", "CODEX_HOME"), ("claude", "CLAUDE_CONFIG_DIR")] {
            let folder = env::var_os(var)
                .filter(|_| !isolated)
                .map(PathBuf::from)
                .unwrap_or_else(|| home.join(format!(".{agent}")));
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

    pub fn destination<'a>(
        &'a self,
        key: &str,
        text: &'a str,
    ) -> Result<(String, &'a Path, &'a str)> {
        let text = text.trim();
        ensure!(
            !text.is_empty() && text.encode_utf16().count() <= 32000,
            "Enter a message up to 32,000 characters."
        );
        if !key.is_empty() {
            return Ok((key.split(':').next().unwrap().to_owned(), &self.home, text));
        }
        if let Some((provider, folder, prompt)) = self.shortcut(text) {
            return Ok((provider.into(), folder, prompt));
        }
        Ok((self.default.clone(), &self.folder, text))
    }

    pub fn shortcut<'a>(&'a self, text: &'a str) -> Option<(&'a str, &'a Path, &'a str)> {
        let text = text.trim();
        let mut words = text.split_whitespace();
        let command = words.next()?;
        let provider = self.commands.get(&command.to_ascii_lowercase())?;
        let project = words.next()?;
        let folder = self.projects.get(&project.to_ascii_lowercase())?;
        let prompt = text[command.len()..].trim_start();
        Some((provider, folder, prompt))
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
