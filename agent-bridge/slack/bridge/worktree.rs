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
    fetch: Mutex<()>,
}

impl Worktrees {
    pub fn new(root: PathBuf) -> Self {
        Self {
            root,
            fetch: Mutex::new(()),
        }
    }

    pub async fn prepare(
        &self,
        workspace: &Path,
        thread: &str,
        cancel: &Cancel,
    ) -> WorkResult<git::Worktree> {
        let Some((checkout, relative)) = git::checkout_paths(workspace) else {
            return Ok(git::Worktree::unchanged(workspace.to_path_buf()));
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
        let sha = tokio::select! {
            biased;
            _ = cancelled(cancel) => return Err(HookError::new("cancelled")),
            result = self.main_head(checkout) => result.map_err(|_| HookError::new("worktree_main_unavailable"))?,
        };
        let head = git::worktree_head(checkout, &worktree)
            .await
            .map_err(|_| HookError::new("worktree_failed"))?;
        git::prepare_worktree(
            checkout,
            &worktree,
            relative,
            head.as_deref(),
            sha.trim(),
            "`origin/main`",
        )
        .await
        .map_err(|_| HookError::new("worktree_failed"))
    }

    async fn main_head(&self, checkout: &Path) -> Result<String, String> {
        let _guard = self.fetch.lock().await;
        git::run(
            checkout,
            &[
                "fetch",
                "--no-tags",
                "--no-recurse-submodules",
                "--no-write-fetch-head",
                "--",
                "origin",
                "+refs/heads/main:refs/remotes/origin/main",
            ],
        )
        .await?;
        git::run(
            checkout,
            &["rev-parse", "--verify", "refs/remotes/origin/main"],
        )
        .await
    }
}
