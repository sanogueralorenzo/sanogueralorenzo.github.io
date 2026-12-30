use super::Event;
use crate::git;
use std::path::Path;

pub async fn prepare(
    root: &Path,
    workspace: &Path,
    event: &Event,
    sha: &str,
) -> Result<git::Worktree, String> {
    if sha.len() != 40 || !sha.bytes().all(|b| b.is_ascii_hexdigit()) {
        return Err("GitHub returned an invalid PR commit".into());
    }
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
    let head = git::worktree_head(checkout, &worktree).await?;
    if head.as_deref() != Some(sha) {
        fetch(checkout, event).await?;
    }
    git::prepare_worktree(
        checkout,
        &worktree,
        relative,
        head.as_deref(),
        sha,
        "The PR",
    )
    .await
}

async fn matching_remote(checkout: &Path, repo: &str) -> Result<String, String> {
    for remote in git::run(checkout, &["remote"]).await?.lines() {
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
            return Ok(remote.to_owned());
        }
    }
    Err("Configured checkout has no remote for this GitHub repository".into())
}

async fn fetch(checkout: &Path, event: &Event) -> Result<(), String> {
    let remote = matching_remote(checkout, &event.repo).await?;
    let reference = format!("refs/pull/{}/head", event.pull);
    git::run(
        checkout,
        &[
            "fetch",
            "--no-tags",
            "--no-recurse-submodules",
            "--no-write-fetch-head",
            "--",
            &remote,
            &reference,
        ],
    )
    .await
    .map_err(|_| "Could not fetch the GitHub PR head from the configured checkout")?;
    Ok(())
}
