pub mod errors;
pub mod process;
pub mod reply;

use serde::{Deserialize, Serialize};
use std::{
    borrow::Cow,
    collections::BTreeMap,
    env, fs,
    os::unix::fs::PermissionsExt,
    path::{Path, PathBuf},
    sync::Arc,
};

#[derive(Deserialize, PartialEq, Serialize)]
#[serde(deny_unknown_fields)]
pub struct Command {
    pub start: Vec<String>,
    pub resume: Vec<String>,
}
pub type Commands = Arc<BTreeMap<String, Command>>;

impl Command {
    pub fn uses_adapter(&self, adapter: &str) -> bool {
        self.start
            .iter()
            .any(|arg| Path::new(arg).ends_with(adapter))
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

pub fn load_commands(home: &Path) -> Result<Commands, String> {
    #[derive(Deserialize)]
    #[serde(deny_unknown_fields)]
    struct Config {
        commands: BTreeMap<String, Command>,
    }
    let source =
        fs::read(home.join("config.json")).map_err(|_| "Cannot read agent configuration")?;
    let raw: Config = serde_json::from_slice(&source).map_err(|_| "Invalid configuration JSON")?;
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

pub fn providers(commands: &Commands) -> Vec<&'static str> {
    ["codex", "claude"]
        .into_iter()
        .filter(|name| {
            let adapter = format!("{name}.py");
            commands
                .values()
                .any(|command| command.uses_adapter(&adapter))
        })
        .collect()
}

pub type Routed<'a, 't> = (Vec<(String, &'a Command)>, &'t str);

pub fn route<'a, 't>(
    configured: &'a BTreeMap<String, Command>,
    text: &'t str,
) -> Result<Routed<'a, 't>, String> {
    if text.is_empty() || text.starts_with(char::is_whitespace) || text.chars().count() > 12000 {
        return Err("Invalid request".into());
    }
    let (key, request) = text
        .split_once(char::is_whitespace)
        .ok_or("Request needs a keyword and text")?;
    let mut request = request.trim();
    if request.is_empty() {
        return Err("Request is empty".into());
    }
    let key = key.to_ascii_lowercase();
    let command = configured.get(&key).ok_or("Unknown keyword")?;
    let mut commands = vec![(key, command)];
    let (second, rest) = request
        .split_once(char::is_whitespace)
        .unwrap_or((request, ""));
    let second = second.to_ascii_lowercase();
    if second != commands[0].0
        && let Some(other) = configured.get(&second)
    {
        request = rest.trim();
        if request.is_empty() {
            return Err("Request is empty".into());
        }
        if command == other {
            return Err("Choose two distinct commands".into());
        }
        commands.push((second, other));
    }
    Ok((commands, request))
}

pub fn format_prompt<'a>(
    mut prompt: String,
    heading: &str,
    messages: impl Iterator<Item = (&'a str, Cow<'a, str>)>,
    request: &str,
) -> String {
    let mut messages = messages.peekable();
    if messages.peek().is_some() {
        prompt.push_str(heading);
        prompt.push('\n');
        for (author, body) in messages {
            prompt.push_str("> ");
            push_quoted(&mut prompt, author);
            prompt.push_str(": ");
            push_quoted(&mut prompt, &body);
            prompt.push('\n');
        }
        prompt.push('\n');
    }
    if !prompt.is_empty() {
        prompt.push_str("Request:\n");
    }
    prompt.push_str(request);
    prompt
}

fn push_quoted(output: &mut String, text: &str) {
    let mut lines = text.split('\n');
    output.push_str(lines.next().unwrap());
    for line in lines {
        output.push_str("\n> ");
        output.push_str(line);
    }
}
