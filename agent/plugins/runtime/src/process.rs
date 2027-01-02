use agent_engine::{CodexThread, Engine, Exchange, Generation};
use agent_plugin_sdk::{Contribution, Event, Hook, Request};
use anyhow::{Context, Result, bail, ensure};
use serde::{Serialize, de::DeserializeOwned};
use std::{path::Path, process::Stdio, time::Duration};
use tokio::{
    io::{AsyncBufReadExt, AsyncReadExt, AsyncWriteExt, BufReader},
    process::{Child, ChildStdin, ChildStdout, Command},
    time::timeout,
};

pub enum Scope<'a> {
    Thread(&'a CodexThread),
    Chat(&'a Engine, &'a Exchange),
}

impl Scope<'_> {
    async fn respond(&self, request: Request, input: &mut ChildStdin) -> Result<()> {
        match (self, request) {
            (Self::Thread(thread), Request::SupportsChatgptModel(model)) => {
                send(input, thread.supports_chatgpt_model(&model).await?).await
            }
            (Self::Chat(engine, row), Request::RecentContext(limit)) => {
                ensure!((1..=32).contains(&limit), "Invalid context limit.");
                send(input, engine.recent_context(row, limit).await?).await
            }
            (_, Request::Generate(task)) => {
                let task = Generation {
                    source: task.source,
                    model: task.model,
                    effort: task.effort,
                    instructions: task.instructions,
                    rules: task.rules,
                    prompt: task.prompt,
                    schema: task.schema,
                };
                let result = match self {
                    Self::Thread(thread) => thread.generate_isolated(task).await?,
                    Self::Chat(engine, row) => engine.generate_isolated(row, task).await?,
                };
                send(input, result).await
            }
            _ => bail!("Unsupported request for this event."),
        }
    }
}

fn start(path: &Path, args: &[&str]) -> Result<Child> {
    Ok(Command::new(path)
        .args(args)
        .current_dir(path.parent().context("Missing plugin directory.")?)
        .env_clear()
        .stdin(Stdio::piped())
        .stdout(Stdio::piped())
        .stderr(Stdio::null())
        .kill_on_drop(true)
        .spawn()?)
}

async fn send(input: &mut ChildStdin, value: impl Serialize) -> Result<()> {
    let mut line = serde_json::to_vec(&value)?;
    line.push(b'\n');
    Ok(input.write_all(&line).await?)
}

async fn receive<T: DeserializeOwned>(reader: &mut BufReader<ChildStdout>) -> Result<T> {
    let mut line = Vec::new();
    reader
        .take(1024 * 1024)
        .read_until(b'\n', &mut line)
        .await?;
    ensure!(
        line.last() == Some(&b'\n'),
        "Invalid or missing plugin response."
    );
    Ok(serde_json::from_slice(&line)?)
}

pub async fn describe(path: &Path) -> Result<Vec<Hook>> {
    timeout(Duration::from_secs(3), async {
        let mut child = start(path, &["--describe"])?;
        let hooks: Vec<Hook> = receive(&mut BufReader::new(child.stdout.take().unwrap())).await?;
        ensure!(
            child.wait().await?.success() && !hooks.is_empty(),
            "Invalid plugin."
        );
        Ok(hooks)
    })
    .await?
}

pub async fn invoke(path: &Path, event: Event, scope: Scope<'_>) -> Result<Contribution> {
    timeout(Duration::from_secs(60), async {
        let mut child = start(path, &[])?;
        let mut input = child.stdin.take().unwrap();
        let mut reader = BufReader::new(child.stdout.take().unwrap());
        send(&mut input, event).await?;
        loop {
            let request = receive(&mut reader).await?;
            if let Request::Finish(output) = request {
                drop(input);
                ensure!(child.wait().await?.success(), "Plugin failed.");
                return Ok(output);
            }
            tokio::select! {
                result = scope.respond(request, &mut input) => result?,
                _ = child.wait() => bail!("Plugin exited during request."),
            }
        }
    })
    .await?
}
