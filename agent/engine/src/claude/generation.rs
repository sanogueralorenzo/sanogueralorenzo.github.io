use crate::Generation;
use anyhow::{Result, ensure};
use std::{path::Path, process::Stdio, time::Duration};
use tokio::{io::AsyncWriteExt, process::Command, time::timeout};

pub(crate) async fn generate(home: &Path, task: Generation) -> Result<String> {
    let mut command = Command::new("claude");
    command.arg("-p");
    if let Some(model) = task.model.as_deref() {
        command.args(["--model", model]);
    }
    if let Some(effort) = task.effort.as_deref() {
        command.args(["--effort", effort]);
    }
    let mut child = command
        .current_dir(std::env::temp_dir())
        .env("CLAUDE_CONFIG_DIR", home)
        .args([
            "--safe-mode",
            "--no-session-persistence",
            "--tools",
            "",
            "--strict-mcp-config",
            "--disallowedTools",
            "mcp__*",
            "--system-prompt",
            &format!("{} {}", task.instructions, task.rules),
        ])
        .stdin(Stdio::piped())
        .stdout(Stdio::piped())
        .stderr(Stdio::null())
        .kill_on_drop(true)
        .spawn()?;
    child
        .stdin
        .take()
        .unwrap()
        .write_all(task.prompt.as_bytes())
        .await?;
    let output = timeout(Duration::from_secs(30), child.wait_with_output()).await??;
    ensure!(output.status.success(), "Generation failed.");
    Ok(String::from_utf8(output.stdout)?)
}
