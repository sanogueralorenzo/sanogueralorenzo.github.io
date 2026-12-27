use crate::{Host, access::Device, config::Route, turn::Thread};
use anyhow::{Context, Result, ensure};
use axum::{
    body::Body,
    http::header,
    response::{IntoResponse, Response},
};
use serde_json::json;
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
        yield Ok::<_,std::convert::Infallible>(json!({"sdp":answer,"session":session}).to_string() + "\n");
        loop {
            tokio::select! {
                event = events.recv() => {
                    if let Some(Err(error)) = event {
                        yield Ok(json!({"error":error.to_string()}).to_string() + "\n");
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
