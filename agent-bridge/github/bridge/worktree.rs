use super::{Event, api};
use crate::git;
use std::path::{Path, PathBuf};

pub async fn prepare(root: &Path, workspace: &Path, event: &Event) -> Result<PathBuf, String> {
    let repo = &event.repo;
    let pr = event.pull;
    let (checkout, relative) = git::checkout_paths(workspace)
        .ok_or("Configured GitHub directory is outside a Git checkout")?;
    let (owner, name) = repo.split_once('/').unwrap();
    let worktree = root
        .join(owner)
        .join(name)
        .join(format!("pr-{pr}"))
        .join(name);
    if !worktree.exists() {
        let pull: api::Pull = api::get(&event.pull_endpoint()).await?;
        let sha = &pull.head.sha;
        if sha.len() != 40 || !sha.bytes().all(|b| b.is_ascii_hexdigit()) {
            return Err("GitHub returned an invalid PR commit".into());
        }
        let remotes = git::run(checkout, &["remote"]).await?;
        let mut selected = None;
        for remote in remotes.lines() {
            let key = format!("remote.{remote}.url");
            let Ok(url) = git::run(checkout, &["config", "--get", &key]).await else {
                continue;
            };
            let url = url.trim().trim_end_matches('/').trim_end_matches(".git");
            if [
                "https://github.com/",
                "git@github.com:",
                "ssh://git@github.com/",
            ]
            .iter()
            .any(|prefix| {
                url.strip_prefix(prefix)
                    .is_some_and(|value| value.eq_ignore_ascii_case(repo))
            }) {
                selected = Some(remote);
                break;
            }
        }
        let remote =
            selected.ok_or("Configured checkout has no remote for this GitHub repository")?;
        let reference = format!("refs/pull/{pr}/head");
        git::run(
            checkout,
            &[
                "fetch",
                "--no-tags",
                "--no-write-fetch-head",
                "--",
                remote,
                &reference,
            ],
        )
        .await
        .map_err(|_| "Could not fetch the GitHub PR head from the configured checkout")?;
        git::add_worktree(checkout, &worktree, sha)
            .await
            .map_err(|_| "Could not create a worktree at the GitHub PR commit")?;
    }
    git::verify_worktree(checkout, &worktree).await?;
    git::worktree_directory(&worktree, relative)
        .ok_or_else(|| "Configured GitHub directory is unavailable in the PR worktree".into())
}
