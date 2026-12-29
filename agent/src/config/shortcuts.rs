use super::Route;
use crate::Host;

fn word(text: &str) -> (&str, &str) {
    let (token, rest) = text.split_once(char::is_whitespace).unwrap_or((text, ""));
    (token, rest.trim_start())
}

fn keyword(token: &str) -> &str {
    token.trim_matches([
        '.', ',', ':', ';', '!', '?', '"', '\'', '“', '”', '‘', '’', '…', '—', '–', '(', ')', '[',
        ']',
    ])
}

impl Host {
    pub fn shortcut<'a>(&self, text: &'a str) -> Option<(Route, &'a str)> {
        let (command, rest) = word(text);
        let command = command.to_ascii_lowercase();
        let commands = &self.config.commands;
        let provider = commands
            .get(&command)
            .or_else(|| commands.get(keyword(&command)))?;
        let (project, prompt) = word(rest);
        let project = match keyword(project).to_ascii_lowercase() {
            _ if rest.is_empty() => self.store.lock().defaults.project.clone(),
            name if self.config.projects.contains_key(&name) => name,
            name if name == "home" => "~".to_owned(),
            _ => return None,
        };
        let route = Route {
            provider: provider.clone(),
            project,
        };
        Some((route, prompt))
    }
}
