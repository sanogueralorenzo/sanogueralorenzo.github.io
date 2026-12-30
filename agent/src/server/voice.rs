use crate::{access::Device, server::Host};
use agent_engine::{Route, voice::Connection};
use anyhow::{Result, ensure};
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
    let connection = host.engine.call(&key, route, offer).await?;
    ensure!(device.allowed(), "Device disconnected.");
    host.engine.register_call(&connection);
    let Connection {
        call,
        session,
        answer,
        mut events,
        ..
    } = connection;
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
