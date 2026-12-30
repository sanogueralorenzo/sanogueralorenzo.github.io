use std::{
    fs,
    path::{Path, PathBuf},
};
use tokio::process::Command;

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
    command.current_dir(checkout).args(args);
    let output = crate::command::output(&mut command, None, 1024 * 1024)
        .await
        .map_err(|_| "Git command failed")?;
    String::from_utf8(output).map_err(|_| "Git returned invalid output".into())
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
    update: Update,
}

enum Update {
    Unchanged,
    Updated,
    Blocked(String),
}

impl Worktree {
    pub fn unchanged(directory: PathBuf) -> Self {
        Self {
            directory,
            update: Update::Unchanged,
        }
    }

    pub fn prompt(&self, prompt: String) -> String {
        match &self.update {
            Update::Unchanged => prompt,
            Update::Blocked(warning) => format!(
                "{warning}\nPreserve local work. The bridge will include this warning in the reply.\n\n{prompt}"
            ),
            Update::Updated => format!(
                "The worktree has been updated. Recheck the current files before answering.\n\n{prompt}"
            ),
        }
    }

    pub fn with_warning(&self, body: String) -> String {
        if let Update::Blocked(warning) = &self.update {
            format!("{warning}\n\n{body}")
        } else {
            body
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
    let update = match head {
        None => {
            add_worktree(checkout, worktree, sha).await?;
            Update::Unchanged
        }
        Some(head) if head != sha => {
            if let Some(reason) = update_blocker(worktree, sha).await? {
                Update::Blocked(format!(
                    "⚠️ **Outdated worktree.** Using `{head:.8}` because {reason}. {target} is at `{sha:.8}`."
                ))
            } else {
                run(
                    worktree,
                    &["switch", "--detach", "--no-overwrite-ignore", sha],
                )
                .await
                .map_err(|_| "Could not safely update the worktree")?;
                Update::Updated
            }
        }
        Some(_) => Update::Unchanged,
    };
    let directory = worktree_directory(worktree, relative)
        .ok_or("Configured directory is unavailable in the worktree")?;
    Ok(Worktree { directory, update })
}

async fn update_blocker(worktree: &Path, sha: &str) -> Result<Option<&'static str>, String> {
    let branch = run(worktree, &["rev-parse", "--abbrev-ref", "HEAD"]).await?;
    if branch.trim() != "HEAD" {
        return Ok(Some("a local branch is checked out"));
    }
    let mut status = Command::new("git");
    status.current_dir(worktree).args([
        "status",
        "--porcelain",
        "--untracked-files=normal",
        "--ignore-submodules=none",
    ]);
    if crate::command::has_output(&mut status)
        .await
        .map_err(|_| "Git status failed")?
    {
        return Ok(Some("the worktree has local changes"));
    }
    let local = run(worktree, &["rev-list", "-1", "HEAD", "--not", sha]).await?;
    if !local.is_empty() {
        return Ok(Some("the worktree has commits outside the target history"));
    }
    Ok(None)
}
