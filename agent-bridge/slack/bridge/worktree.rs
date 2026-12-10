use crate::{
    agent::{
        errors::{HookError, WorkResult},
        process::{Cancel, cancelled},
    },
    git,
};
use sha2::{Digest, Sha256};
use std::path::{Path, PathBuf};
use tokio::sync::Mutex;

pub struct Worktrees {
    root: PathBuf,
    create: Mutex<()>,
}

impl Worktrees {
    pub fn new(root: PathBuf) -> Self {
        Self {
            root,
            create: Mutex::new(()),
        }
    }

    pub async fn prepare(
        &self,
        workspace: &Path,
        thread: &str,
        cancel: &Cancel,
    ) -> WorkResult<PathBuf> {
        let Some(checkout) = workspace
            .ancestors()
            .find(|path| path.join(".git").exists())
        else {
            return Ok(workspace.to_path_buf());
        };
        let key = Sha256::new()
            .chain_update(thread)
            .chain_update(b"\0")
            .chain_update(workspace.as_os_str().as_encoded_bytes())
            .finalize();
        let name = checkout
            .file_name()
            .ok_or_else(|| HookError::new("worktree_failed"))?;
        let worktree = self.root.join(format!("{key:x}")).join(name);
        let creation = tokio::select! {
            biased;
            _ = cancelled(cancel) => return Err(HookError::new("cancelled")),
            creation = self.create.lock() => creation,
        };
        if !worktree.exists() {
            tokio::select! {
                biased;
                _ = cancelled(cancel) => return Err(HookError::new("cancelled")),
                result = git::run(checkout, &[
                    "fetch",
                    "--no-tags",
                    "--no-recurse-submodules",
                    "--no-write-fetch-head",
                    "--",
                    "origin",
                    "+refs/heads/main:refs/remotes/origin/main",
                ]) => result.map_err(|_| HookError::new("worktree_main_unavailable"))?,
            };
            git::add_worktree(checkout, &worktree, "refs/remotes/origin/main")
                .await
                .map_err(|_| HookError::new("worktree_failed"))?;
        }
        drop(creation);
        let source = git::common_dir(checkout).await;
        let actual = git::common_dir(&worktree).await;
        if !matches!((source, actual), (Ok(source), Ok(actual)) if source == actual) {
            return Err(HookError::new("worktree_failed"));
        }
        let directory = worktree.join(workspace.strip_prefix(checkout).unwrap());
        if !directory.is_dir() {
            return Err(HookError::new("workspace_missing"));
        }
        Ok(directory)
    }
}
