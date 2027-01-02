use anyhow::Result;
use serde::{Deserialize, Serialize, de::DeserializeOwned};
use serde_json::Value;
use std::io::{self, Write};

#[derive(Clone, Copy, Deserialize, Serialize, PartialEq, Eq, PartialOrd, Ord)]
pub enum Hook {
    ThreadCreated,
    ComposerSuggestion,
}

#[derive(Deserialize, Serialize)]
pub enum Event {
    ThreadCreated { input: String },
    ComposerSuggestion { codex: bool },
}

#[derive(Deserialize, Serialize)]
pub enum Contribution {
    None,
    NameIfEmpty(String),
    Suggestion(String),
}

#[derive(Deserialize, Serialize)]
pub struct Generation {
    pub source: String,
    pub model: Option<String>,
    pub effort: Option<String>,
    pub instructions: String,
    pub rules: String,
    pub prompt: String,
    pub schema: Value,
}

#[derive(Deserialize)]
pub struct Turn {
    pub user: String,
    pub assistant: String,
}

#[derive(Deserialize, Serialize)]
pub enum Request {
    RecentContext(usize),
    SupportsChatgptModel(String),
    Generate(Generation),
    Finish(Contribution),
}

fn read<T: DeserializeOwned>() -> Result<T> {
    let mut line = String::new();
    io::stdin().read_line(&mut line)?;
    Ok(serde_json::from_str(&line)?)
}

fn write(message: impl Serialize) -> Result<()> {
    let mut out = io::stdout().lock();
    serde_json::to_writer(&mut out, &message)?;
    out.write_all(b"\n")?;
    Ok(out.flush()?)
}

pub fn run(hooks: &[Hook], handle: fn(Event) -> Result<Contribution>) -> Result<()> {
    if std::env::args().nth(1).as_deref() == Some("--describe") {
        return write(hooks);
    }
    write(Request::Finish(handle(read()?)?))
}

pub fn recent_context(limit: usize) -> Result<Vec<Turn>> {
    write(Request::RecentContext(limit))?;
    read()
}

pub fn supports_chatgpt_model(model: &str) -> Result<bool> {
    write(Request::SupportsChatgptModel(model.into()))?;
    read()
}

pub fn generate(task: Generation) -> Result<String> {
    write(Request::Generate(task))?;
    read()
}
