use std::{io, process::Stdio, time::Duration};
use tokio::{
    io::{AsyncReadExt, AsyncWriteExt},
    process::Command,
    time::timeout,
};

pub struct Group {
    pid: Option<u32>,
    agent: bool,
}
impl Group {
    pub fn agent(pid: u32) -> Self {
        Self {
            pid: Some(pid),
            agent: true,
        }
    }
    pub fn exited(&mut self) {
        if let Some(pid) = self.pid.take() {
            unsafe {
                libc::kill(-(pid as i32), libc::SIGKILL);
            }
        }
    }
}
impl Drop for Group {
    fn drop(&mut self) {
        if self.agent
            && let Some(pid) = self.pid
            && let Ok(output) = std::process::Command::new("ps")
                .args(["-axo", "pid=,ppid="])
                .output()
        {
            let parents: Vec<(u32, u32)> = String::from_utf8_lossy(&output.stdout)
                .lines()
                .filter_map(|line| {
                    let mut fields = line.split_whitespace();
                    Some((fields.next()?.parse().ok()?, fields.next()?.parse().ok()?))
                })
                .collect();
            let mut descendants = vec![pid];
            let mut index = 0;
            while index < descendants.len() {
                let parent = descendants[index];
                descendants.extend(
                    parents
                        .iter()
                        .filter(|(_, p)| *p == parent)
                        .map(|(p, _)| *p),
                );
                index += 1;
            }
            for child in descendants.into_iter().skip(1).rev() {
                unsafe {
                    libc::kill(child as i32, libc::SIGKILL);
                }
            }
        }
        self.exited();
    }
}

pub async fn output(
    command: &mut Command,
    input: Option<Vec<u8>>,
    limit: u64,
) -> io::Result<Vec<u8>> {
    let mut child = command
        .env("GIT_TERMINAL_PROMPT", "0")
        .process_group(0)
        .kill_on_drop(true)
        .stderr(Stdio::null())
        .stdout(Stdio::piped())
        .stdin(if input.is_some() {
            Stdio::piped()
        } else {
            Stdio::null()
        })
        .spawn()?;
    let _group = Group {
        pid: child.id(),
        agent: false,
    };
    let mut stdout = child.stdout.take().unwrap().take(limit + 1);
    let stdin = child.stdin.take();
    let work = async {
        let write = async move {
            if let (Some(mut stdin), Some(data)) = (stdin, input) {
                stdin.write_all(&data).await?;
            }
            Ok::<_, io::Error>(())
        };
        let mut output = Vec::new();
        let read = async {
            if stdout.read_to_end(&mut output).await? as u64 > limit {
                return Err(io::Error::other("Command output too large"));
            }
            Ok(())
        };
        let (_, _, status) = tokio::try_join!(write, read, child.wait())?;
        if !status.success() {
            return Err(io::Error::other("Command failed"));
        }
        Ok(output)
    };
    timeout(Duration::from_secs(90), work).await?
}
