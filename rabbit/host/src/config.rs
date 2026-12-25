use anyhow::{Context, Result, bail, ensure};
use indexmap::{IndexMap, IndexSet};
use regex::Regex;
use serde::Deserialize;
use std::{
    collections::HashSet,
    env, fs,
    path::{Path, PathBuf},
    sync::LazyLock,
};

#[derive(Default, Deserialize)]
#[serde(default, rename_all = "camelCase")]
struct Settings {
    commands: IndexMap<String, String>,
    default_command: Option<String>,
    projects: IndexMap<String, String>,
    instances: IndexMap<String, IndexMap<String, String>>,
}

pub struct Provider {
    pub label: String,
    pub home: PathBuf,
    pub codex: bool,
}

pub struct Config {
    pub home: PathBuf,
    pub providers: IndexMap<String, Provider>,
    pub default: String,
    pub roots: IndexSet<PathBuf>,
    projects: IndexMap<String, PathBuf>,
    commands: IndexMap<String, String>,
    instances: IndexMap<String, String>,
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
        let file = home.join(".agent-remote/config.json");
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
        let roots = std::iter::once(home.clone())
            .chain(projects.values().cloned())
            .collect();
        let mut commands = IndexMap::new();
        let mut labels = IndexMap::new();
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
            if !labels.contains_key(&agent)
                || cfg
                    .default_command
                    .as_ref()
                    .is_some_and(|c| c.eq_ignore_ascii_case(&label))
            {
                labels.insert(agent, label);
            }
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
            if agent == "codex" || labels.contains_key(agent) {
                providers.insert(
                    agent.to_owned(),
                    Provider {
                        label: labels.get(agent).cloned().unwrap_or_else(|| agent.into()),
                        home: folder,
                        codex: agent == "codex",
                    },
                );
            }
        }
        let mut instances = IndexMap::new();
        for (label, mut homes) in cfg.instances {
            let name = alias(&label)?;
            let primary = homes
                .shift_remove("defaultCommand")
                .as_deref()
                .map(resolve)
                .transpose()?
                .unwrap_or_else(|| default.clone());
            ensure!(
                !commands.contains_key(&name)
                    && instances.insert(name.clone(), primary.clone()).is_none(),
                "Ambiguous instance: {label}"
            );
            ensure!(
                homes.contains_key(&primary),
                "Missing {primary} home for {label}"
            );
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
                let title = if agent == primary {
                    label.clone()
                } else {
                    format!("{} {label}", labels.get(&agent).unwrap_or(&agent))
                };
                providers.insert(
                    format!("{agent}-{name}"),
                    Provider {
                        label: title,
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
            roots,
            projects,
            commands,
            instances,
        })
    }

    pub fn destination<'a>(
        &'a self,
        key: &str,
        provider: Option<&str>,
        project: Option<&str>,
        text: &'a str,
    ) -> Result<(String, &'a Path, &'a str)> {
        let text = text.trim();
        ensure!(
            !text.is_empty() && text.encode_utf16().count() <= 32000,
            "Enter a message up to 32,000 characters."
        );
        if !key.is_empty() {
            ensure!(project.is_none(), "Choose a project or a thread.");
            return Ok((key.split(':').next().unwrap().to_owned(), &self.home, text));
        }
        if let Some(folder) = project {
            let folder = self
                .roots
                .get(Path::new(folder))
                .context("Project unavailable. Refresh and try again.")?;
            return Ok((
                provider.context("Choose a provider.")?.to_owned(),
                folder,
                text,
            ));
        }
        let (command, text) = prefix(text, &self.commands);
        let (instance, text) = prefix(text, &self.instances);
        let agent = match (command, instance) {
            (cmd, Some((name, default))) => format!("{}-{name}", cmd.map_or(default, |(_, v)| v)),
            (Some((_, agent)), None) => agent.clone(),
            _ => provider.unwrap_or(&self.default).to_owned(),
        };
        if text.is_empty() {
            bail!("Enter a request after the command.")
        }
        static WORD: LazyLock<Regex> =
            LazyLock::new(|| Regex::new(r"https?://\S+|[\p{L}\p{M}\p{N}_-]+").unwrap());
        let folder = WORD
            .find_iter(&text.to_lowercase())
            .find_map(|word| self.projects.get(word.as_str()))
            .unwrap_or(&self.home);
        Ok((agent, folder, text))
    }
}

fn prefix<'a, 'b>(
    text: &'a str,
    names: &'b IndexMap<String, String>,
) -> (Option<(&'b String, &'b String)>, &'a str) {
    let token = text.split_whitespace().next().unwrap_or_default();
    let lower = token.to_ascii_lowercase();
    let key = if names.contains_key(&lower) {
        &lower
    } else {
        lower.strip_suffix([',', ':']).unwrap_or(&lower)
    };
    if let Some(i) = names.get_index_of(key) {
        (names.get_index(i), text[token.len()..].trim_start())
    } else {
        (None, text)
    }
}
