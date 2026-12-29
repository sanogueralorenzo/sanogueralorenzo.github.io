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
            .or_else(|| commands.get(keyword(&command)));
        let (folder, prompt) = word(rest);
        let (provider, project) = match provider {
            Some(id) if rest.is_empty() => (id.clone(), self.store.lock().defaults.project.clone()),
            Some(id) => (id.clone(), self.config.project_keyword(folder)?),
            None if rest.is_empty() => {
                let project = self.config.project_keyword(&command)?;
                (self.store.lock().defaults.provider.clone(), project)
            }
            None => return None,
        };
        Some((Route { provider, project }, prompt))
    }
}

impl super::Config {
    fn project_keyword(&self, text: &str) -> Option<String> {
        match keyword(text).to_ascii_lowercase() {
            name if self.projects.contains_key(&name) => Some(name),
            name if matches!(name.as_str(), "home" | "~") => Some("~".into()),
            _ => None,
        }
    }
}
