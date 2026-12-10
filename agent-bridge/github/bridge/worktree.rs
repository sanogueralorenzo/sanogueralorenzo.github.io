use crate::git;
use std::path::{Path, PathBuf};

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
    let worktree = root
        .join(owner)
        .join(name)
        .join(format!("pr-{pr}"))
        .join(sha)
        .join(name);
    if !worktree.exists() {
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
    let actual = git::run(&worktree, &["rev-parse", "HEAD"]).await?;
    let local_repo = git::common_dir(checkout).await?;
    let worktree_repo = git::common_dir(&worktree).await?;
    let status = git::run(&worktree, &["status", "--porcelain"]).await?;
    if actual.trim() != sha || local_repo.trim() != worktree_repo.trim() || !status.is_empty() {
        return Err(
            "GitHub worktree has changed. Restore the pinned checkout before retrying.".into(),
        );
    }
    Ok(worktree)
}
