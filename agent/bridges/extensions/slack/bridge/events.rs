use crate::pairing::equal;
use axum::extract::ws::{Message, WebSocket};
use serde::{Deserialize, Serialize};
use std::time::Duration;
use tokio::{sync::watch, time::timeout};

#[derive(Deserialize)]
#[serde(tag = "type", rename_all = "lowercase", deny_unknown_fields)]
enum Incoming {
    Authenticate { token: String },
    Ping,
}
#[derive(Serialize)]
#[serde(tag = "type", rename_all = "lowercase")]
enum Outgoing<'a> {
    Settings {
        keywords: Vec<&'a String>,
        projects: Vec<&'a String>,
    },
    Job {
        job: &'a str,
    },
    Pong,
}
async fn send(socket: &mut WebSocket, value: Outgoing<'_>) -> bool {
    timeout(
        Duration::from_secs(5),
        socket.send(Message::Text(serde_json::to_string(&value).unwrap().into())),
    )
    .await
    .is_ok_and(|v| v.is_ok())
}
pub(crate) async fn stream(
    mut socket: WebSocket,
    slack: &super::Slack,
    mut closing: watch::Receiver<bool>,
    token: String,
    mut rotated: watch::Receiver<u64>,
) {
    let Ok(Some(Ok(Message::Text(auth)))) = timeout(Duration::from_secs(5), socket.recv()).await
    else {
        return;
    };
    let Ok(Incoming::Authenticate { token: auth }) = serde_json::from_str(&auth) else {
        return;
    };
    if !equal(&auth, &token) {
        return;
    }
    if rotated.has_changed().unwrap_or(true) || *closing.borrow() {
        return;
    }
    let mut events = slack.events();
    if !send(
        &mut socket,
        Outgoing::Settings {
            keywords: slack.runtime.config.commands.entries.keys().collect(),
            projects: slack.runtime.config.projects.keys().collect(),
        },
    )
    .await
    {
        return;
    }
    loop {
        tokio::select! {
            _ = closing.changed() => break,
            _ = rotated.changed() => break,
            message = timeout(Duration::from_secs(45),socket.recv()) => {
                match message {
                    Ok(Some(Ok(Message::Text(text)))) => {
                        if !matches!(serde_json::from_str(&text), Ok(Incoming::Ping))
                            || !send(&mut socket,Outgoing::Pong).await {
                            break;
                        }
                    }
                    Ok(Some(Ok(Message::Ping(data)))) => {
                        if !timeout(Duration::from_secs(5),socket.send(Message::Pong(data)))
                            .await.is_ok_and(|v|v.is_ok()) {
                            break;
                        }
                    }
                    Ok(Some(Ok(Message::Pong(_)))) => {}
                    _ => break,
                }
            }
            event = events.recv() => {
                let Ok(event) = event else { break };
                if rotated.has_changed().unwrap_or(true) || *closing.borrow()
                    || !send(&mut socket,Outgoing::Job {job:&event}).await {
                    break;
                }
            }
        }
    }
}
