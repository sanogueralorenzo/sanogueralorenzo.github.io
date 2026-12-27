use crate::{Host, access::Device, config::Route, turn::Thread};
use anyhow::{Context, Result, ensure};
use axum::{
    body::Body,
    http::header,
    response::{IntoResponse, Response},
};
use serde::Serialize;
#[derive(Serialize)]
struct Answer {
    sdp: String,
    session: String,
}
use std::{sync::Arc, time::Duration};

pub async fn web(
    host: Arc<Host>,
    mut device: Device,
    key: String,
    route: Option<Route>,
    offer: String,
) -> Result<Response> {
    let (provider, folder, thread) = if key.is_empty() {
        let (provider, folder) = match route {
            Some(route) => host.config.resolve(&route)?,
            None => ("codex", host.config.folder.as_path()),
        };
        (provider, folder, None)
    } else {
        let (provider, id) = key.split_once(':').context("Select a Codex chat.")?;
        let store = host.store.lock();
        let chat = store.threads.get(&key).context("Select the chat again.")?;
        ensure!(
            !chat.session.busy,
            "Wait for the current turn to finish before calling."
        );
        (provider, host.config.folder.as_path(), Some(id))
    };
    let api = host
        .codex
        .get(provider)
        .context("Live voice requires a Codex chat.")?;
    let mut call = super::Call::new(api, &host.access)?;
    let (id, answer, mut events) = super::connecting(call.connect(thread, folder, offer)).await?;
    ensure!(device.allowed(), "Device disconnected.");
    let session = format!("{provider}:{id}");
    if thread.is_none() {
        let mut chat = Thread::default();
        chat.session.key = session.clone();
        chat.session.cwd = folder.to_string_lossy().into_owned();
        host.store
            .lock()
            .threads
            .entry(session.clone())
            .or_insert(chat);
    }
    let body = async_stream::stream! {
        let _call = call;
        yield serde_json::to_string(&Answer{sdp:answer,session}).map(|s|s+"\n");
        loop {
            tokio::select! {
                event = events.recv() => {
                    if let Some(Err(error)) = event {
                        yield serde_json::to_string(&crate::server::Reply::Error{error:error.to_string()}).map(|s|s+"\n");
                    }
                    break;
                },
                _ = tokio::time::sleep(Duration::from_secs(10)) => {
                    if !device.allowed() { break }
                    yield Ok("\n".into());
                }
            }
        }
    };
    Ok((
        [(header::CONTENT_TYPE, "application/x-ndjson")],
        Body::from_stream(body),
    )
        .into_response())
}
