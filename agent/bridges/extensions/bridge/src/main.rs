mod agent;
mod command;
mod config;
mod git;
#[path = "../../github/bridge/mod.rs"]
mod github;
mod home;
mod pairing;
mod server;
#[path = "../../slack/bridge/mod.rs"]
mod slack;

use std::{path::PathBuf, time::Duration};

#[tokio::main(flavor = "current_thread")]
async fn run() -> Result<(), String> {
    let mut args = std::env::args().skip(1);
    let action = args.next().unwrap_or_else(|| "--help".into());
    if ["--help", "-h"].contains(&action.as_str()) {
        println!("Agent Bridge: serve --home PATH [--port PORT] | config --home PATH");
        return Ok(());
    }
    if !["serve", "config"].contains(&action.as_str()) {
        return Err("Expected serve or config".into());
    }
    let mut home = None;
    let mut port = 19736u16;
    while let Some(flag) = args.next() {
        let value = args.next().ok_or("Missing option value")?;
        match flag.as_str() {
            "--home" => home = Some(PathBuf::from(value)),
            "--port" if action == "serve" => port = value.parse().map_err(|_| "Invalid port")?,
            _ => return Err("Unknown option".into()),
        }
    }
    let home = home::private_home(home.ok_or("--home is required")?)?;
    if action == "config" {
        let config = config::Config::load(&home)?;
        println!("{}", serde_json::to_string(&config.summary()).unwrap());
        Ok(())
    } else {
        server::serve(home, port, Duration::from_secs(600)).await
    }
}
fn main() {
    unsafe {
        libc::umask(0o077);
    }
    for (key, _) in std::env::vars_os() {
        if key.to_str().is_some_and(|k| {
            k.starts_with("SLACK_")
                || k.starts_with("AGENT_SLACK_")
                || k.starts_with("AGENT_BRIDGE_")
        }) {
            unsafe { std::env::remove_var(key) };
        }
    }
    if let Err(error) = run() {
        eprintln!("Agent Bridge: {error}");
        std::process::exit(1);
    }
}
