use agent_engine::{Config, Route};
use serde::Serialize;
use std::path::Path;

#[derive(Serialize)]
pub(super) struct Destinations<'a> {
    providers: Vec<&'a String>,
    dictation: Vec<&'a String>,
    projects: Vec<&'a String>,
    #[serde(flatten)]
    defaults: &'a Route,
}

pub(super) fn destinations<'a>(config: &'a Config, defaults: &'a Route) -> Destinations<'a> {
    Destinations {
        providers: config.providers.keys().collect(),
        dictation: config
            .providers
            .keys()
            .filter(|id| config.dictation_provider(id).is_some())
            .collect(),
        projects: config.projects.keys().collect(),
        defaults,
    }
}

pub(super) fn project_label<'a>(config: &'a Config, cwd: &'a str) -> (&'a str, bool) {
    let path = Path::new(cwd);
    if let Some((name, _)) = config
        .projects
        .iter()
        .filter(|&(_, folder)| {
            path == folder || (folder != &config.home && path.starts_with(folder))
        })
        .max_by_key(|(_, folder)| folder.components().count())
    {
        return (name, true);
    }
    let folder = path.file_name().and_then(|s| s.to_str()).unwrap_or(cwd);
    (folder, false)
}
