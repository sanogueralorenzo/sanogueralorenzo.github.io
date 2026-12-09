use super::api;
use std::{
    fs,
    path::{Path, PathBuf},
};

pub async fn prepare(
    root: &Path,
    repo: &str,
    checkout: &Path,
    pr: u64,
    sha: &str,
) -> Result<PathBuf, String> {
    if sha.len() != 40 || !sha.bytes().all(|b| b.is_ascii_hexdigit()) {
        return Err("GitHub returned an invalid PR commit".into());
    }
    let (owner, name) = repo.split_once('/').unwrap();
    let folder = root.join(format!("browser-hooks-{owner}-{name}-{pr}-{sha}"));
    let worktree = folder.join(name);
    if !worktree.exists() {
        let remotes = api::run("git", &["remote"], Some(checkout), None).await?;
        let mut selected = None;
        for remote in remotes.lines() {
            let key = format!("remote.{remote}.url");
            let Ok(url) = api::run("git", &["config", "--get", &key], Some(checkout), None).await
            else {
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
        api::run(
            "git",
            &[
                "fetch",
                "--no-tags",
                "--no-write-fetch-head",
                "--",
                remote,
                &reference,
            ],
            Some(checkout),
            None,
        )
        .await
        .map_err(|_| "Could not fetch the GitHub PR head from the configured checkout")?;
        fs::create_dir_all(folder).map_err(|_| "Cannot create the GitHub worktree folder")?;
        api::run(
            "git",
            &[
                "worktree",
                "add",
                "--detach",
                worktree.to_str().ok_or("Invalid GitHub worktree path")?,
                sha,
            ],
            Some(checkout),
            None,
        )
        .await
        .map_err(|_| "Could not create a worktree at the GitHub PR commit")?;
    }
    let actual = api::run("git", &["rev-parse", "HEAD"], Some(&worktree), None).await?;
    let local_repo = api::run(
        "git",
        &["rev-parse", "--path-format=absolute", "--git-common-dir"],
        Some(checkout),
        None,
    )
    .await?;
    let worktree_repo = api::run(
        "git",
        &["rev-parse", "--path-format=absolute", "--git-common-dir"],
        Some(&worktree),
        None,
    )
    .await?;
    let status = api::run("git", &["status", "--porcelain"], Some(&worktree), None).await?;
    if actual.trim() != sha || local_repo.trim() != worktree_repo.trim() || !status.is_empty() {
        return Err(
            "GitHub worktree has changed. Restore the pinned checkout before retrying.".into(),
        );
    }
    Ok(worktree)
}
