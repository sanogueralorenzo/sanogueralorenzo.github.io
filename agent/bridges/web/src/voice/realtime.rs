use crate::{access::Device, server::Host};
use agent_engine::Route;
use anyhow::{Context, Result, ensure};
use axum::{
    body::Body,
    http::header,
    response::{IntoResponse, Response},
};
use serde::Serialize;
use std::{sync::Arc, time::Duration};

#[derive(Serialize)]
struct Answer {
    sdp: String,
    session: String,
}

pub async fn web(
    host: Arc<Host>,
    mut device: Device,
    key: String,
    route: Option<Route>,
    offer: String,
) -> Result<Response> {
    let engine = &host.engine;
    let (provider, folder, thread) = if key.is_empty() {
        let (provider, folder) = match route {
            Some(route) => engine.config.resolve(&route)?,
            None => engine.defaults()?,
        };
        (provider, folder, None)
    } else {
        let (provider, id) = key.split_once(':').context("Select a Codex chat.")?;
        let busy = engine.read(|store| store.thread(&key).map(|t| t.session.busy));
        ensure!(
            !busy.context("Select the chat again.")?,
            "Wait for the current turn to finish before calling."
        );
        (provider, engine.config.home.as_path(), Some(id))
    };
    validate(&offer)?;
    let mut call = engine.realtime(provider)?;
    let (id, answer, mut events) = connecting(call.connect(thread, folder, offer)).await?;
    ensure!(device.allowed(), "Device disconnected.");
    let session = format!("{provider}:{id}");
    if thread.is_none() {
        engine.register_realtime(&session, folder);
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

pub async fn connecting<T>(setup: impl Future<Output = Result<T>>) -> Result<T> {
    tokio::time::timeout(Duration::from_secs(30), setup)
        .await
        .context("Voice connection timed out.")?
}

pub fn validate(offer: &str) -> Result<()> {
    ensure!(
        offer.starts_with("v=0") && offer.len() <= 65536 && offer.contains("m=audio "),
        "Invalid voice offer."
    );
    Ok(())
}
