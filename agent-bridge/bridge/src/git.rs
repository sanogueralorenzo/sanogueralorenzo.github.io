use std::{fs, path::Path, process::Stdio, time::Duration};
use tokio::{process::Command, time::timeout};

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

pub async fn add_worktree(checkout: &Path, worktree: &Path, revision: &str) -> Result<(), String> {
    let path = worktree.to_str().ok_or("Invalid worktree path")?;
    fs::create_dir_all(worktree.parent().ok_or("Invalid worktree path")?)
        .map_err(|_| "Cannot create the worktree folder")?;
    run(checkout, &["worktree", "add", "--detach", path, revision]).await?;
    Ok(())
}

pub async fn verify_worktree(checkout: &Path, worktree: &Path) -> Result<(), String> {
    let args = &["rev-parse", "--path-format=absolute", "--git-common-dir"];
    if !worktree.join(".git").is_file() || run(checkout, args).await? != run(worktree, args).await?
    {
        return Err("Worktree does not belong to the configured checkout".into());
    }
    Ok(())
}
