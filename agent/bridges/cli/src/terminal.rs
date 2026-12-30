use crate::task::{self, Action, Event, Request};
use anyhow::{Context, Result};
use std::{
    io::{self, BufRead, IsTerminal, Write},
    process::ExitCode,
};

pub async fn run(prompt: Option<String>) -> Result<ExitCode> {
    let machine = prompt.is_none();
    let (input, mut lines) = tokio::sync::mpsc::channel(4);
    let mut reading = machine || io::stdin().is_terminal();
    if reading {
        std::thread::spawn(move || {
            for line in io::stdin().lock().lines().map_while(Result::ok) {
                if input.blocking_send(line).is_err() {
                    break;
                }
            }
        });
    }
    let prompt = match prompt {
        Some(text) => text,
        None => {
            serde_json::from_str::<Request>(&lines.recv().await.context("Missing request")?)?.prompt
        }
    };
    let mut task = task::start(prompt);
    let mut approval = None;
    let mut code = ExitCode::FAILURE;
    loop {
        tokio::select! {
            _ = tokio::signal::ctrl_c() => { let _ = task.actions.send(Action::Stop).await; }
            line = lines.recv(), if reading => {
                let action = match line {
                    None => {
                        reading = false;
                        Action::Stop
                    }
                    Some(text) if machine => serde_json::from_str(&text).unwrap_or(Action::Stop),
                    Some(text) => match text.trim() {
                        "stop" => Action::Stop,
                        reply @ ("allow" | "deny") => {
                            let Some(id) = approval.take() else { continue };
                            Action::Approve { id, allow: reply == "allow" }
                        }
                        _ => continue,
                    }
                };
                let _ = task.actions.send(action).await;
            }
            event = task.events.recv() => {
                let Some(event) = event else { break };
                if matches!(event, Event::Done { .. }) { code = ExitCode::SUCCESS }
                if machine {
                    println!("{}", serde_json::to_string(&event)?);
                    io::stdout().flush()?;
                    continue;
                }
                match event {
                    Event::Started { route } => eprintln!("{} · {}", route.provider, route.project),
                    Event::Working { progress, approval: request, .. } => {
                        if let Some(text) = progress { eprintln!("{text}") }
                        approval = request.map(|request| {
                            if reading {
                                eprintln!("Approval requested: {}\nType allow or deny.", request.text);
                            }
                            request.id
                        });
                        if !reading && let Some(id) = approval.take() {
                            let _ = task.actions.send(Action::Approve { id, allow: false }).await;
                        }
                    }
                    Event::Done { answer, url } => {
                        println!("{answer}");
                        eprintln!("{url}");
                    }
                    Event::Error { message } => eprintln!("{message}"),
                    Event::Stopped => eprintln!("Stopped."),
                }
            }
        }
    }
    task.worker.await?;
    Ok(code)
}
