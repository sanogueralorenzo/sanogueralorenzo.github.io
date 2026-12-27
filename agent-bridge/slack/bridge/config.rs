use crate::agent::{self, Command, Commands};
use regex::Regex;
use serde::Deserialize;
use std::{
    collections::BTreeMap,
    env, fs,
    path::{Path, PathBuf},
    sync::LazyLock,
};

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Raw {
    workspace: String,
    #[serde(default)]
    projects: BTreeMap<String, String>,
}
pub struct Config {
    pub projects: BTreeMap<String, PathBuf>,
    pub commands: Commands,
}
pub struct Route<'a> {
    pub commands: Vec<(String, &'a Command)>,
    pub project: Option<PathBuf>,
    pub request: String,
    pub stop: bool,
}
fn path(text: &str) -> Result<PathBuf, String> {
    let p = if text == "~" || text.starts_with("~/") {
        PathBuf::from(env::var_os("HOME").ok_or("HOME is missing")?)
            .join(text.strip_prefix("~/").unwrap_or(""))
    } else {
        PathBuf::from(text)
    };
    let p = fs::canonicalize(p).map_err(|_| "Configured directories must exist")?;
    if !p.is_dir() {
        return Err("Configured directories must exist".into());
    }
    Ok(p)
}
impl Config {
    pub fn load(home: &Path, commands: Commands) -> Result<Option<Self>, String> {
        let source = match fs::read(home.join("integrations/slack/config.json")) {
            Ok(source) => source,
            Err(error) if error.kind() == std::io::ErrorKind::NotFound => return Ok(None),
            Err(_) => return Err("Cannot read Slack configuration".into()),
        };
        let raw: Raw = serde_json::from_slice(&source)
            .map_err(|_| "Invalid Slack config. Use workspace and projects only.")?;
        static ALIAS: LazyLock<Regex> =
            LazyLock::new(|| Regex::new(r"\A[a-z][a-z0-9_-]*\z").unwrap());
        let workspace = path(&raw.workspace)?;
        let mut projects = BTreeMap::new();
        for (alias, directory) in raw.projects {
            if !ALIAS.is_match(&alias) {
                return Err("Invalid project alias".into());
            }
            projects.insert(alias, path(&directory)?);
        }
        if projects.is_empty() {
            projects.insert("workspace".into(), workspace);
        }
        if projects.keys().any(|alias| commands.contains_key(alias)) {
            return Err("Slack project aliases must differ from command keywords".into());
        }
        Ok(Some(Self { commands, projects }))
    }
    pub fn route(&self, text: &str) -> Option<Route<'_>> {
        let (commands, request) = agent::route(&self.commands, text).ok()?;
        let stop = commands.len() == 1 && request.eq_ignore_ascii_case("stop");
        let (first, rest) = request
            .split_once(char::is_whitespace)
            .unwrap_or((request, ""));
        let key = first.to_ascii_lowercase();
        if self.commands.contains_key(&key) {
            return None;
        }
        let project = if stop { None } else { self.projects.get(&key) };
        let request = if project.is_some() {
            rest.trim_start()
        } else {
            request
        };
        if request.is_empty() {
            return None;
        }
        Some(Route {
            commands,
            project: project.cloned(),
            request: request.into(),
            stop,
        })
    }
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
pub struct Message {
    pub ts: String,
    pub user: String,
    pub text: String,
    #[serde(skip)]
    pub prefix_bytes: u32,
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
pub struct Event {
    pub team: String,
    pub user: String,
    pub channel: String,
    pub ts: String,
    pub thread_ts: String,
    pub text: String,
    pub messages: Vec<Message>,
    pub history_after: Option<String>,
}
pub fn timestamp(text: &str) -> bool {
    static TS: LazyLock<Regex> =
        LazyLock::new(|| Regex::new(r"\A[0-9]{1,15}\.[0-9]{1,6}\z").unwrap());
    TS.is_match(text)
}
impl Event {
    pub fn validate(&self) -> Result<(), String> {
        static TEAM: LazyLock<Regex> =
            LazyLock::new(|| Regex::new(r"\A[A-Z][A-Z0-9]{1,30}\z").unwrap());
        static USER: LazyLock<Regex> =
            LazyLock::new(|| Regex::new(r"\A[UW][A-Z0-9]{1,30}\z").unwrap());
        static CHANNEL: LazyLock<Regex> =
            LazyLock::new(|| Regex::new(r"\A[CDG][A-Z0-9]{1,30}\z").unwrap());
        if !TEAM.is_match(&self.team)
            || !USER.is_match(&self.user)
            || !CHANNEL.is_match(&self.channel)
            || !timestamp(&self.ts)
            || !timestamp(&self.thread_ts)
            || self.history_after.as_ref().is_some_and(|ts| !timestamp(ts))
            || self.messages.len() > 1000
            || self
                .messages
                .iter()
                .any(|m| !timestamp(&m.ts) || m.text.chars().count() > 12000)
        {
            return Err("Invalid message envelope".into());
        }
        Ok(())
    }
}
