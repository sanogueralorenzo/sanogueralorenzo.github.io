use std::{
    fs,
    path::{Path, PathBuf},
    process::Stdio,
    time::Duration,
};
use tokio::{process::Command, time::timeout};

pub fn checkout_paths(workspace: &Path) -> Option<(&Path, &Path)> {
    let root = workspace
        .ancestors()
        .find(|path| path.join(".git").exists())?;
    Some((root, workspace.strip_prefix(root).ok()?))
}

fn worktree_directory(worktree: &Path, relative: &Path) -> Option<PathBuf> {
    let directory = worktree.join(relative).canonicalize().ok()?;
    (directory.starts_with(worktree) && directory.is_dir()).then_some(directory)
}

pub async fn run(checkout: &Path, args: &[&str]) -> Result<String, String> {
    let mut command = Command::new("git");
    command
        .current_dir(checkout)
        .args(args)
        .env("GIT_TERMINAL_PROMPT", "0")
        .stdin(Stdio::null())
        .kill_on_drop(true);
    let output = timeout(Duration::from_secs(90), command.output())
        .await
        .map_err(|_| "Git command timed out")?
        .map_err(|_| "Cannot run Git")?;
    if !output.status.success() {
        return Err("Git command failed".into());
    }
    String::from_utf8(output.stdout).map_err(|_| "Git returned invalid output".into())
}

async fn add_worktree(checkout: &Path, worktree: &Path, revision: &str) -> Result<(), String> {
    let path = worktree.to_str().ok_or("Invalid worktree path")?;
    fs::create_dir_all(worktree.parent().ok_or("Invalid worktree path")?)
        .map_err(|_| "Cannot create the worktree folder")?;
    run(checkout, &["worktree", "add", "--detach", path, revision]).await?;
    Ok(())
}

pub struct Worktree {
    pub directory: PathBuf,
    warning: Option<String>,
    updated: bool,
}

impl Worktree {
    pub fn unchanged(directory: PathBuf) -> Self {
        Self {
            directory,
            warning: None,
            updated: false,
        }
    }

    pub fn prompt(&self, prompt: String) -> String {
        if let Some(warning) = &self.warning {
            format!(
                "{warning}\nPreserve local work. The bridge will include this warning in the reply.\n\n{prompt}"
            )
        } else if self.updated {
            format!(
                "The worktree has been updated. Recheck the current files before answering.\n\n{prompt}"
            )
        } else {
            prompt
        }
    }

    pub fn warn(&self, body: &mut String) {
        if let Some(warning) = &self.warning {
            body.insert_str(0, &format!("{warning}\n\n"));
        }
    }
}

pub async fn worktree_head(checkout: &Path, worktree: &Path) -> Result<Option<String>, String> {
    if !worktree.exists() {
        return Ok(None);
    }
    let args = &["rev-parse", "--path-format=absolute", "--git-common-dir"];
    if !worktree.join(".git").is_file() || run(checkout, args).await? != run(worktree, args).await?
    {
        return Err("Worktree does not belong to the configured checkout".into());
    }
    let head = run(worktree, &["rev-parse", "--verify", "HEAD"]).await?;
    Ok(Some(head.trim().to_owned()))
}

pub async fn prepare_worktree(
    checkout: &Path,
    worktree: &Path,
    relative: &Path,
    head: Option<&str>,
    sha: &str,
    target: &str,
) -> Result<Worktree, String> {
    let mut warning = None;
    let mut updated = false;
    match head {
        None => add_worktree(checkout, worktree, sha).await?,
        Some(head) if head != sha => {
            if let Some(reason) = update_blocker(worktree, sha).await? {
                warning = Some(format!(
                    "⚠️ **Outdated worktree.** Using `{head:.8}` because {reason}. {target} is at `{sha:.8}`."
                ));
            } else {
                run(
                    worktree,
                    &["switch", "--detach", "--no-overwrite-ignore", sha],
                )
                .await
                .map_err(|_| "Could not safely update the worktree")?;
                updated = true;
            }
        }
        Some(_) => {}
    }
    let directory = worktree_directory(worktree, relative)
        .ok_or("Configured directory is unavailable in the worktree")?;
    Ok(Worktree {
        directory,
        warning,
        updated,
    })
}

async fn update_blocker(worktree: &Path, sha: &str) -> Result<Option<&'static str>, String> {
    let branch = run(worktree, &["rev-parse", "--abbrev-ref", "HEAD"]).await?;
    if branch.trim() != "HEAD" {
        return Ok(Some("a local branch is checked out"));
    }
    let changes = run(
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
    let local = run(worktree, &["rev-list", "-1", "HEAD", "--not", sha]).await?;
    if !local.is_empty() {
        return Ok(Some("the worktree has commits outside the target history"));
    }
    Ok(None)
}
