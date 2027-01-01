mod task;
mod terminal;

use anyhow::{Result, bail};
use std::{env, process::ExitCode};

#[tokio::main(flavor = "current_thread")]
async fn main() -> Result<ExitCode> {
    let args: Vec<_> = env::args().skip(1).collect();
    match args.as_slice() {
        [flag] if flag == "--stdio" => return terminal::run(None).await,
        [] => bail!("Use agent-run \"[command] [project] task\""),
        [flag, ..] if matches!(flag.as_str(), "--help" | "-h") => {
            println!("Usage: agent-run \"[command] [project] task\" | --stdio");
        }
        [prompt] => return terminal::run(Some(prompt.clone())).await,
        _ => bail!("Quote your whole task as one argument."),
    }
    Ok(ExitCode::SUCCESS)
}
