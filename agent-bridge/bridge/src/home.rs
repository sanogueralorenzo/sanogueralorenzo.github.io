use std::path::{Path, PathBuf};

fn resolve(path: &Path) -> std::io::Result<PathBuf> {
    if path.exists() {
        return path.canonicalize();
    }
    let parent = resolve(
        path.parent()
            .ok_or_else(|| std::io::Error::other("Invalid home"))?,
    )?;
    Ok(parent.join(
        path.file_name()
            .ok_or_else(|| std::io::Error::other("Invalid home"))?,
    ))
}
pub fn private_home(path: PathBuf) -> Result<PathBuf, String> {
    let path = if path.is_absolute() {
        path
    } else {
        std::env::current_dir()
            .map_err(|_| "Cannot read current directory")?
            .join(path)
    };
    let home = resolve(&path).map_err(|_| "Cannot resolve private home")?;
    for path in [
        &home,
        &home.join("extension"),
        &home.join("integrations"),
        &home.join("worktrees"),
    ] {
        let path = resolve(path).map_err(|_| "Cannot resolve private home")?;
        if path.ancestors().any(|parent| parent.join(".git").exists()) {
            return Err("Keep private Agent Bridge files outside the public repository".into());
        }
    }
    Ok(home)
}
#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn private_data_inside_a_git_checkout_is_rejected_before_writing() {
        let temp = tempfile::tempdir().unwrap();
        std::fs::write(temp.path().join(".git"), "synthetic-worktree").unwrap();
        let home = temp.path().join("private");
        assert!(private_home(home.clone()).is_err());
        assert!(!home.exists());
    }
}
