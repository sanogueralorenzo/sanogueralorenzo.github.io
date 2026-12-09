pub mod errors;
pub mod process;
pub mod reply;

use serde::{Deserialize, Serialize};
use std::collections::BTreeMap;

#[derive(Clone, Deserialize, PartialEq, Serialize)]
#[serde(deny_unknown_fields)]
pub struct Command {
    pub start: Vec<String>,
    pub resume: Vec<String>,
}
pub type Routed<'a> = (Vec<(String, &'a Command)>, &'a str);

pub fn route<'a>(
    configured: &'a BTreeMap<String, Command>,
    text: &'a str,
) -> Result<Routed<'a>, String> {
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
    let mut commands = vec![(key.clone(), command)];
    let (second, rest) = request
        .split_once(char::is_whitespace)
        .unwrap_or((request, ""));
    let second = second.to_ascii_lowercase();
    if second != key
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
