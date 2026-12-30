#[cfg(feature = "remote")]
mod remote;
mod task;
mod terminal;

use anyhow::{Result, bail};
use std::{env, process::ExitCode};

#[tokio::main(flavor = "current_thread")]
async fn main() -> Result<ExitCode> {
    let args: Vec<_> = env::args().skip(1).collect();
    match args.as_slice() {
        [flag] if flag == "--stdio" => return terminal::run(None).await,
        #[cfg(feature = "remote")]
        [flag, address] if flag == "pair" => remote::pair(address.parse()?)?,
        #[cfg(feature = "remote")]
        [flag] if flag == "serve" => remote::serve().await?,
        [] => bail!("Use agent-run \"[command] [project] task\""),
        [flag, ..] if matches!(flag.as_str(), "--help" | "-h") => {
            println!("Usage: agent-run \"[command] [project] task\" | --stdio");
            #[cfg(feature = "remote")]
            println!("       agent-run pair IP:PORT | serve");
        }
        [flag, ..] if matches!(flag.as_str(), "pair" | "serve") => {
            bail!("Use agent-run pair IP:PORT or agent-run serve with the remote build.")
        }
        [prompt] => return terminal::run(Some(prompt.clone())).await,
        _ => bail!("Quote your whole task as one argument."),
    }
    Ok(ExitCode::SUCCESS)
}
