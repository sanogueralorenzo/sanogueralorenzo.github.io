use super::{
    Command,
    errors::{HookError, WorkResult},
    reply::{Reply, valid_chat_url},
};
use crate::command::Group;
use serde::Deserialize;
use std::{path::Path, process::Stdio};
use tokio::{
    io::{AsyncBufReadExt, AsyncRead, AsyncReadExt, AsyncWriteExt, BufReader},
    process::Command as Process,
    sync::watch,
};

pub type Cancel = watch::Sender<bool>;
pub async fn cancelled(cancel: &Cancel) {
    let mut receiver = cancel.subscribe();
    if !*receiver.borrow_and_update() {
        let _ = receiver.changed().await;
    }
}
const LIMIT: u64 = 1024 * 1024;

async fn drain_stderr(stream: impl AsyncRead + Unpin) -> WorkResult<()> {
    let size = tokio::io::copy(&mut stream.take(LIMIT + 1), &mut tokio::io::sink())
        .await
        .map_err(|_| HookError::new("command_failed"))?;
    if size > LIMIT {
        return Err(HookError::new("output_limit"));
    }
    Ok(())
}

#[derive(Deserialize)]
#[serde(rename_all = "lowercase")]
enum Checkpoint {
    Session,
}

#[derive(Deserialize)]
struct Failure {
    #[serde(default)]
    code: String,
    #[serde(default)]
    provider: String,
}

#[derive(Deserialize)]
#[serde(untagged)]
enum Frame {
    Session {
        #[serde(rename = "type")]
        _kind: Checkpoint,
        session_id: String,
    },
    Error {
        error: Failure,
    },
    Answer(Reply),
}

fn validate_session(session: &str, expected: Option<&str>) -> WorkResult<()> {
    if session.trim().is_empty() || session.contains('\0') || session.chars().count() > 200 {
        return Err(HookError::new("invalid_response"));
    }
    if expected.is_some_and(|s| s != session) {
        return Err(HookError::new("session_invalid"));
    }
    Ok(())
}
enum Output {
    Empty,
    Answer(Reply),
    Failure(HookError),
}

async fn output(
    stream: impl AsyncRead + Unpin,
    expected: Option<&str>,
    checkpoint: &mut impl FnMut(&str) -> WorkResult<()>,
) -> WorkResult<Output> {
    let mut reader = BufReader::new(stream.take(LIMIT + 1));
    let mut total = 0;
    let mut announced = None;
    let mut result = Output::Empty;
    let mut line = Vec::new();
    loop {
        line.clear();
        let n = reader
            .read_until(b'\n', &mut line)
            .await
            .map_err(|_| HookError::new("command_failed"))?;
        if n == 0 {
            return Ok(result);
        }
        total += n;
        if total as u64 > LIMIT {
            return Err(HookError::new("output_limit"));
        }
        let invalid = || HookError::new("invalid_response");
        if !matches!(result, Output::Empty)
            || line.iter().find(|b| !b.is_ascii_whitespace()) != Some(&b'{')
        {
            return Err(invalid());
        }
        let frame: Frame = serde_json::from_slice(&line).map_err(|_| invalid())?;
        match frame {
            Frame::Session { session_id, .. } if announced.is_none() => {
                validate_session(&session_id, expected)?;
                checkpoint(&session_id)?;
                announced = Some(session_id);
            }
            Frame::Session { .. } => return Err(invalid()),
            Frame::Error { error } => {
                result = Output::Failure(HookError::from_parts(&error.code, &error.provider))
            }
            Frame::Answer(mut reply) => {
                validate_session(&reply.session, announced.as_deref().or(expected))?;
                if reply.answer.trim().is_empty()
                    || reply.answer.chars().count() > 12000
                    || reply
                        .chat_url
                        .as_ref()
                        .is_some_and(|url| !valid_chat_url(url, &reply.session))
                {
                    return Err(invalid());
                }
                if reply.answer.len() != reply.answer.trim().len() {
                    reply.answer = reply.answer.trim().into();
                }
                result = Output::Answer(reply);
            }
        }
    }
}

pub fn command(program: &str, workspace: &Path) -> Process {
    let mut cmd = Process::new(program);
    cmd.current_dir(workspace);
    for (key, _) in std::env::vars_os() {
        if key.to_str().is_some_and(|k| {
            k.starts_with("SLACK_")
                || k.starts_with("AGENT_SLACK_")
                || k.starts_with("AGENT_BRIDGE_")
        }) {
            cmd.env_remove(key);
        }
    }
    cmd
}

pub async fn execute(
    command: &Command,
    prompt: String,
    workspace: &Path,
    session: Option<&str>,
    title: Option<&str>,
    cancel: &Cancel,
    mut checkpoint: impl FnMut(&str) -> WorkResult<()>,
) -> WorkResult<Reply> {
    let args = if session.is_some() {
        &command.resume
    } else {
        &command.start
    };
    if *cancel.borrow() {
        return Err(HookError::new("cancelled"));
    }
    let mut cmd = self::command(&args[0], workspace);
    cmd.args(args[1..].iter().map(|a| {
        if a == "{session_id}" {
            session.unwrap_or("")
        } else {
            a
        }
    }))
    .stdin(Stdio::piped())
    .stdout(Stdio::piped())
    .stderr(Stdio::piped())
    .kill_on_drop(true);
    if session.is_none()
        && let Some(title) = title.map(str::trim)
        && !title.is_empty()
        && !title.contains(char::is_control)
    {
        cmd.env("AGENT_BRIDGE_SESSION_TITLE", title);
    }
    unsafe {
        cmd.pre_exec(|| {
            if libc::setsid() < 0 {
                Err(std::io::Error::last_os_error())
            } else {
                Ok(())
            }
        });
    }
    let mut child = cmd.spawn().map_err(|e| {
        HookError::new(if e.kind() == std::io::ErrorKind::NotFound {
            "missing_cli"
        } else {
            "command_failed"
        })
    })?;
    let mut group = Group::agent(child.id().unwrap());
    let mut stdin = child.stdin.take().unwrap();
    let write = async move {
        match stdin.write_all(prompt.as_bytes()).await {
            Ok(()) => Ok(()),
            Err(e) if e.kind() == std::io::ErrorKind::BrokenPipe => Ok(()),
            Err(_) => Err(HookError::new("command_failed")),
        }
    };
    let stdout = child.stdout.take().unwrap();
    let stderr = child.stderr.take().unwrap();
    let result = {
        let work = async {
            let wait = async {
                let result = child
                    .wait()
                    .await
                    .map_err(|_| HookError::new("command_failed"));
                if result.is_ok() {
                    group.exited();
                }
                result
            };
            let (stdout, (), status, ()) = tokio::try_join!(
                output(stdout, session, &mut checkpoint),
                drain_stderr(stderr),
                wait,
                write
            )?;
            Ok::<_, HookError>((stdout, status))
        };
        tokio::select! {
            biased;
            _=cancelled(cancel)=>Err(HookError::new("cancelled")),
            result=work=>result,
        }
    };
    // Kill descendants on every outcome, including when the group leader exits first.
    drop(group);
    let _ = child.wait().await;
    let (stdout, status) = result?;
    match (stdout, status.success()) {
        (Output::Failure(error), _) => Err(error),
        (_, false) => Err(HookError::new("command_failed")),
        (Output::Empty, true) => Err(HookError::new("invalid_response")),
        (Output::Answer(reply), true) => Ok(reply),
    }
}
