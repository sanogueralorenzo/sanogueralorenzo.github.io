use crate::{
    agent::{Command, Commands},
    github, slack,
};
use serde::{Deserialize, Serialize};
use std::{
    collections::BTreeMap,
    env, fs,
    os::unix::fs::PermissionsExt,
    path::{Path, PathBuf},
    sync::Arc,
};

pub struct Config {
    pub commands: Commands,
    pub slack: Option<slack::Config>,
    pub github: Option<github::Config>,
}

#[derive(Serialize)]
pub struct Summary<'a> {
    keywords: Vec<&'a String>,
    providers: Vec<&'static str>,
}

impl Config {
    pub fn load(home: &Path) -> Result<Self, String> {
        let commands = load_commands(home)?;
        Ok(Self {
            slack: slack::Config::load(home, commands.clone())?,
            github: github::Config::load(home)?,
            commands,
        })
    }

    pub fn summary(&self) -> Summary<'_> {
        Summary {
            keywords: self.commands.keys().collect(),
            providers: providers(&self.commands),
        }
    }
}

fn executable(name: &str) -> Result<String, String> {
    let paths = if name.contains('/') {
        vec![PathBuf::from(name)]
    } else {
        env::split_paths(&env::var_os("PATH").unwrap_or_default())
            .map(|dir| dir.join(name))
            .collect()
    };
    paths
        .into_iter()
        .find(|p| {
            p.is_file()
                && p.metadata()
                    .is_ok_and(|m| m.permissions().mode() & 0o111 != 0)
        })
        .and_then(|p| fs::canonicalize(p).ok())
        .map(|p| p.to_string_lossy().into_owned())
        .ok_or_else(|| "Configured executable not found".into())
}

fn load_commands(home: &Path) -> Result<Commands, String> {
    #[derive(Deserialize)]
    #[serde(deny_unknown_fields)]
    struct CommandFile {
        commands: BTreeMap<String, Command>,
    }
    let source =
        fs::read(home.join("config.json")).map_err(|_| "Cannot read agent configuration")?;
    let raw: CommandFile =
        serde_json::from_slice(&source).map_err(|_| "Invalid configuration JSON")?;
    if raw.commands.is_empty() {
        return Err("Commands must not be empty".into());
    }
    let mut commands = BTreeMap::new();
    for (key, mut command) in raw.commands {
        if !(1..=40).contains(&key.len()) || !key.bytes().all(|byte| byte.is_ascii_graphic()) {
            return Err(
                "Keywords must be 1 to 40 printable ASCII characters without spaces".into(),
            );
        }
        let key = key.to_ascii_lowercase();
        for (args, resume) in [(&mut command.start, false), (&mut command.resume, true)] {
            if args.is_empty()
                || args.iter().any(|arg| arg.contains('\0'))
                || args.iter().any(|a| a == "{session_id}") != resume
            {
                return Err("Commands need start and resume argument arrays".into());
            }
            args[0] = executable(&args[0])?;
        }
        if commands.insert(key, command).is_some() {
            return Err("Duplicate keywords".into());
        }
    }
    Ok(Arc::new(commands))
}

fn providers(commands: &Commands) -> Vec<&'static str> {
    ["codex", "claude"]
        .into_iter()
        .filter(|name| {
            let adapter = format!("{name}.py");
            commands
                .values()
                .flat_map(|command| &command.start)
                .any(|arg| Path::new(arg).ends_with(&adapter))
        })
        .collect()
}
