use super::Route;
use crate::Engine;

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

impl Engine {
    pub fn shortcut<'a>(&self, text: &'a str) -> Option<(Route, &'a str)> {
        let (first, rest) = word(text);
        let (second, prompt) = word(rest);
        let (provider, project, prompt) =
            if let Some(provider) = self.config.provider_keyword(first) {
                match self.config.project_keyword(second) {
                    Some(project) => (provider, project, prompt),
                    None => (
                        provider,
                        self.store.lock().defaults.as_ref()?.project.clone(),
                        rest,
                    ),
                }
            } else {
                let project = self.config.project_keyword(first)?;
                match self.config.provider_keyword(second) {
                    Some(provider) => (provider, project, prompt),
                    None => (
                        self.store.lock().defaults.as_ref()?.provider.clone(),
                        project,
                        rest,
                    ),
                }
            };
        Some((Route { provider, project }, prompt))
    }
}

impl super::Config {
    fn provider_keyword(&self, text: &str) -> Option<String> {
        let command = text.to_ascii_lowercase();
        self.commands
            .get(&command)
            .or_else(|| self.commands.get(keyword(&command)))
            .cloned()
    }

    fn project_keyword(&self, text: &str) -> Option<String> {
        let name = keyword(text).to_ascii_lowercase();
        self.projects.contains_key(&name).then_some(name)
    }
}
