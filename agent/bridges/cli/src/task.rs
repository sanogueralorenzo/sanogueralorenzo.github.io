use agent_engine::{Control, Decision, Executor, Route, session_url};
use anyhow::{Context, Result, bail};
use serde::{Deserialize, Serialize};
use tokio::sync::{mpsc, watch};

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
pub struct Request {
    pub prompt: String,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
pub enum Action {
    Approve { id: String, allow: bool },
    Stop,
}

#[derive(Serialize)]
#[serde(tag = "state", rename_all = "camelCase")]
pub enum Event {
    Started {
        route: Route,
    },
    Working {
        url: String,
        progress: Option<String>,
        approval: Option<Decision>,
    },
    Done {
        url: String,
        answer: String,
    },
    Stopped,
    Error {
        message: String,
    },
}

pub struct Task {
    pub events: mpsc::Receiver<Event>,
    pub actions: mpsc::Sender<Action>,
    pub worker: tokio::task::JoinHandle<()>,
}

pub fn start(prompt: String) -> Task {
    let (send, events) = mpsc::channel(16);
    let (actions, input) = mpsc::channel(4);
    let worker = tokio::spawn(async move {
        if let Err(e) = run(&prompt, input, &send).await {
            let _ = send
                .send(Event::Error {
                    message: format!("{e:#}"),
                })
                .await;
        }
    });
    Task {
        events,
        actions,
        worker,
    }
}

async fn run(
    prompt: &str,
    mut input: mpsc::Receiver<Action>,
    output: &mpsc::Sender<Event>,
) -> Result<()> {
    let executor = Executor::configured(std::env::home_dir().context("Missing home directory.")?)?;
    let (route, task) = executor.task(prompt)?;
    output
        .send(Event::Started {
            route: route.clone(),
        })
        .await?;
    let mut changes = executor.changes();
    let (cancel, stop) = watch::channel(false);
    let turn = executor.execute(task, stop, |_| {});
    tokio::pin!(turn);
    let mut last = None;
    let result = loop {
        tokio::select! {
            result = &mut turn => {
                let (id, answer) = result?;
                if answer.trim().is_empty() {
                    bail!("No final reply received.")
                }
                break Event::Done { url: session_url(&route.provider, &id), answer };
            }
            _ = changes.changed() => {
                let Some(active) = executor.active().pop() else { continue };
                let Some((provider, id)) = active.session.split_once(':') else { continue };
                let state = (active.progress.clone(), active.approval.as_ref().map(|a| a.id.clone()));
                if last.as_ref() == Some(&state) { continue }
                last = Some(state);
                let event = Event::Working {
                    url: session_url(provider, id),
                    progress: active.progress,
                    approval: active.approval,
                };
                if output.try_send(event).is_err() {
                    cancel.send_replace(true);
                    let _ = turn.await;
                    bail!("Client stopped receiving progress.")
                }
            }
            action = input.recv() => {
                let Some(Action::Approve { id, allow }) = action else {
                    cancel.send_replace(true);
                    let _ = turn.await;
                    break Event::Stopped;
                };
                if let Some(active) = executor.active().pop() {
                    let _ = executor.control(&active.session, Control::Approve { id, allow }).await;
                }
            }
        }
    };
    output.send(result).await?;
    Ok(())
}
