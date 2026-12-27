use crate::git;
use serde::Deserialize;
use std::{
    collections::BTreeMap,
    env, fs,
    path::{Path, PathBuf},
};

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
pub struct Config {
    pub(super) repos: BTreeMap<String, PathBuf>,
}

impl Config {
    pub fn load(home: &Path) -> Result<Option<Self>, String> {
        let folder = home.join("integrations/github");
        let source = match fs::read(folder.join("config.json")) {
            Ok(source) => source,
            Err(error) if error.kind() == std::io::ErrorKind::NotFound => return Ok(None),
            Err(_) => return Err("Cannot read GitHub configuration".into()),
        };
        let config: Config =
            serde_json::from_slice(&source).map_err(|_| "Invalid GitHub configuration")?;
        if config.repos.is_empty() {
            return Ok(None);
        }
        let local_home = PathBuf::from(env::var_os("HOME").ok_or("HOME is missing")?);
        let mut repos = BTreeMap::new();
        for (repo, path) in config.repos {
            let valid_part = |part: &str| {
                !part.is_empty()
                    && !matches!(part, "." | "..")
                    && part
                        .bytes()
                        .all(|b| b.is_ascii_alphanumeric() || b"-_.".contains(&b))
            };
            if !repo
                .split_once('/')
                .is_some_and(|(owner, name)| valid_part(owner) && valid_part(name))
                || repo.len() > 140
            {
                return Err("GitHub repository keys must use owner/repo".into());
            }
            let path = path
                .strip_prefix("~")
                .map(|rest| local_home.join(rest))
                .unwrap_or(path);
            let workspace = path
                .canonicalize()
                .map_err(|_| "Configured GitHub directory is missing")?;
            if !path.is_absolute()
                || !workspace.is_dir()
                || git::checkout_paths(&workspace).is_none()
            {
                return Err("Configure an absolute directory within a Git checkout".into());
            }
            if repos.insert(repo.to_ascii_lowercase(), workspace).is_some() {
                return Err("Duplicate GitHub repository".into());
            }
        }
        Ok(Some(Self { repos }))
    }
}
