use super::Event;
use crate::git;
use std::path::{Path, PathBuf};

pub struct Worktree {
    pub directory: PathBuf,
    pub warning: Option<String>,
    updated: bool,
}

impl Worktree {
    pub fn prompt(&self, prompt: String) -> String {
        if let Some(warning) = &self.warning {
            format!(
                "{warning}\nPreserve local work. The bridge will include this warning in the reply.\n\n{prompt}"
            )
        } else if self.updated {
            format!(
                "The PR worktree has been updated. Recheck the current files before answering.\n\n{prompt}"
            )
        } else {
            prompt
        }
    }
}

pub async fn prepare(
    root: &Path,
    workspace: &Path,
    event: &Event,
    sha: &str,
) -> Result<Worktree, String> {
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
    if !worktree.exists() {
        fetch(checkout, event).await?;
        git::add_worktree(checkout, &worktree, sha)
            .await
            .map_err(|_| "Could not create a worktree at the GitHub PR commit")?;
    }
    git::verify_worktree(checkout, &worktree).await?;
    let head = git::run(&worktree, &["rev-parse", "--verify", "HEAD"]).await?;
    let head = head.trim();
    let mut warning = None;
    if head != sha {
        fetch(checkout, event).await?;
        if let Some(reason) = update_blocker(&worktree, sha).await? {
            warning = Some(format!(
                "⚠️ **Outdated worktree.** Using `{head:.8}` because {reason}. The PR is at `{sha:.8}`."
            ));
        } else {
            git::run(
                &worktree,
                &["switch", "--detach", "--no-overwrite-ignore", sha],
            )
            .await
            .map_err(|_| "Could not safely update the GitHub PR worktree")?;
        }
    }
    let directory = git::worktree_directory(&worktree, relative)
        .ok_or("Configured GitHub directory is unavailable in the PR worktree")?;
    Ok(Worktree {
        directory,
        updated: head != sha && warning.is_none(),
        warning,
    })
}

async fn update_blocker(worktree: &Path, sha: &str) -> Result<Option<&'static str>, String> {
    let branch = git::run(worktree, &["rev-parse", "--abbrev-ref", "HEAD"]).await?;
    if branch.trim() != "HEAD" {
        return Ok(Some("a local branch is checked out"));
    }
    let changes = git::run(
        worktree,
        &[
            "status",
            "--porcelain",
            "--untracked-files=normal",
            "--ignore-submodules=none",
        ],
    )
    .await?;
    if !changes.is_empty() {
        return Ok(Some("the worktree has local changes"));
    }
    let local = git::run(worktree, &["rev-list", "-1", "HEAD", "--not", sha]).await?;
    if !local.is_empty() {
        return Ok(Some(
            "the worktree has commits outside the current PR history",
        ));
    }
    Ok(None)
}

async fn fetch(checkout: &Path, event: &Event) -> Result<(), String> {
    let repo = &event.repo;
    let pr = event.pull;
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
    let remote = selected.ok_or("Configured checkout has no remote for this GitHub repository")?;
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
    Ok(())
}
