mod custom;
pub mod errors;
pub mod process;
pub mod reply;

use serde::Deserialize;
use std::{borrow::Cow, collections::BTreeMap, sync::Arc};

#[derive(Clone, Deserialize, Eq, Hash, PartialEq)]
#[serde(untagged)]
pub enum Command {
    Native(agent_engine::Command),
    Custom(Custom),
}

#[derive(Clone, Deserialize, Eq, Hash, PartialEq)]
#[serde(deny_unknown_fields)]
pub struct Custom {
    pub start: Vec<String>,
    pub resume: Vec<String>,
}
pub struct Registry {
    pub entries: BTreeMap<String, Command>,
    pub executor: agent_engine::Executor,
}
pub type Commands = Arc<Registry>;

pub type Routed<'a, 't> = (Vec<(String, &'a Command)>, &'t str);

pub fn route<'a, 't>(configured: &'a Registry, text: &'t str) -> Result<Routed<'a, 't>, String> {
    let configured = &configured.entries;
    if text.is_empty() || text.starts_with(char::is_whitespace) || text.chars().count() > 12000 {
        return Err("Invalid request".into());
    }
    let (key, request) = text
        .split_once(char::is_whitespace)
        .ok_or("Request needs a keyword and text")?;
    let request = request.trim();
    if request.is_empty() {
        return Err("Request is empty".into());
    }
    let key = key.to_ascii_lowercase();
    let command = configured.get(&key).ok_or("Unknown keyword")?;
    let (second, rest) = request
        .split_once(char::is_whitespace)
        .unwrap_or((request, ""));
    let second = second.to_ascii_lowercase();
    if second != key
        && let Some(other) = configured.get(&second)
    {
        let request = rest.trim();
        if request.is_empty() {
            return Err("Request is empty".into());
        }
        if command == other {
            return Err("Choose two distinct commands".into());
        }
        return Ok((vec![(key, command), (second, other)], request));
    }
    Ok((vec![(key, command)], request))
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
