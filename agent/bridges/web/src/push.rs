use crate::access::{Access, Device};
use crate::server::Reply;
use agent_engine::{Event, EventKind};
use anyhow::{Result, ensure};
use base64::{Engine, engine::general_purpose::URL_SAFE_NO_PAD};
use reqwest::{Client, StatusCode, Url};
use serde::Serialize;
use std::{collections::HashMap, time::Duration};
use tokio::sync::broadcast;
use web_push::{
    ContentEncoding, SubscriptionInfo, VapidSignatureBuilder, WebPushMessageBuilder,
    request_builder,
};

#[derive(Serialize)]
struct Alert {
    id: String,
    status: &'static str,
    title: String,
}

type Subscribers = HashMap<String, SubscriptionInfo>;
const FILE: &str = "notifications.json";

impl Access {
    fn signing_key(&self) -> Result<String> {
        let _lock = self.storage.lock()?;
        let mut key: String = self.storage.read("push-key")?;
        if key.is_empty() {
            key = URL_SAFE_NO_PAD.encode(rand::random::<[u8; 32]>());
            self.storage.write("push-key", &key)?;
        }
        Ok(key)
    }

    pub fn push_settings(&self, device: &Device) -> Result<Reply> {
        let key = VapidSignatureBuilder::from_base64_no_sub(&self.signing_key()?)?;
        let entries: Subscribers = self.storage.read(FILE)?;
        Ok(Reply::Notifications {
            public_key: URL_SAFE_NO_PAD.encode(key.get_public_key()),
            enabled: entries.contains_key(&device.id),
        })
    }

    pub fn subscribe(&self, device: &mut Device, mut sub: Option<SubscriptionInfo>) -> Result<()> {
        if let Some(info) = sub.as_mut() {
            let url = Url::parse(&info.endpoint)?;
            let host = url.host_str().unwrap_or_default();
            ensure!(
                url.scheme() == "https"
                    && url.port().is_none()
                    && url.username().is_empty()
                    && url.password().is_none()
                    && (matches!(
                        host,
                        "fcm.googleapis.com"
                            | "updates.push.services.mozilla.com"
                            | "web.push.apple.com"
                    ) || host.ends_with(".notify.windows.com")
                        || host.ends_with(".push.apple.com")
                        || host.ends_with(".push.services.mozilla.com")),
                "This browser's push service is unsupported."
            );
            info.endpoint = url.to_string();
            request(&self.signing_key()?, info, b"{}")?;
        }
        let _lock = self.storage.lock()?;
        ensure!(device.allowed(), "Device disconnected.");
        let mut entries: Subscribers = self.storage.read(FILE)?;
        if let Some(sub) = sub {
            entries.retain(|_, v| v.endpoint != sub.endpoint);
            entries.insert(device.id.clone(), sub);
        } else {
            entries.remove(&device.id);
        }
        self.storage.write(FILE, entries)
    }

    pub fn remove_notifications(&self, id: Option<&str>) -> Result<()> {
        let mut entries: Subscribers = self.storage.read(FILE)?;
        if entries.is_empty() {
            return Ok(());
        }
        if let Some(id) = id {
            entries.remove(id);
        } else {
            entries.clear();
        }
        self.storage.write(FILE, entries)
    }
}

fn request(key: &str, info: &SubscriptionInfo, content: &[u8]) -> Result<reqwest::Request> {
    let mut signature = VapidSignatureBuilder::from_base64(key, info)?;
    signature.add_claim(
        "sub",
        "https://github.com/sanogueralorenzo/sanogueralorenzo.github.io",
    );
    let mut message = WebPushMessageBuilder::new(info);
    message.set_vapid_signature(signature.build()?);
    message.set_payload(ContentEncoding::Aes128Gcm, content);
    message.set_ttl(1800);
    let (parts, body) = request_builder::build_request::<Vec<u8>>(message.build()?).into_parts();
    let mut req = reqwest::Request::new(reqwest::Method::POST, Url::parse(&info.endpoint)?);
    for (name, value) in &parts.headers {
        req.headers_mut().insert(
            reqwest::header::HeaderName::from_bytes(name.as_str().as_bytes())?,
            reqwest::header::HeaderValue::from_bytes(value.as_bytes())?,
        );
    }
    *req.body_mut() = Some(body.into());
    Ok(req)
}

pub fn start(access: Access, mut events: broadcast::Receiver<Event>) {
    tokio::spawn(async move {
        let mut client = None;
        loop {
            let event = match events.recv().await {
                Ok(event) => event,
                Err(broadcast::error::RecvError::Closed) => return,
                Err(broadcast::error::RecvError::Lagged(_)) => {
                    eprintln!("Push notification backlog full.");
                    continue;
                }
            };
            let status = match event.kind {
                EventKind::ApprovalRequested { .. } => "Approval needed",
                EventKind::Completed => "Finished",
                EventKind::Failed(_) => "Failed",
                EventKind::Stopped => continue,
            };
            let event = Alert {
                id: event.request,
                title: event.title,
                status,
            };

            let Ok(entries) = access.storage.read::<Subscribers>(FILE) else {
                continue;
            };
            if entries.is_empty() {
                continue;
            }
            let Ok(key) = access.signing_key() else {
                continue;
            };
            if client.is_none() {
                client = Client::builder()
                    .redirect(reqwest::redirect::Policy::none())
                    .timeout(Duration::from_secs(10))
                    .build()
                    .ok();
            }
            let Some(client) = &client else { continue };
            let Ok(content) = serde_json::to_vec(&event) else {
                continue;
            };
            for (id, info) in entries {
                let Ok(req) = request(&key, &info, &content) else {
                    continue;
                };
                let Ok(response) = client.execute(req).await else {
                    continue;
                };
                if matches!(response.status(), StatusCode::GONE | StatusCode::NOT_FOUND)
                    && let Ok(_guard) = access.storage.lock()
                    && let Ok(current) = access.storage.read::<Subscribers>(FILE)
                    && current.get(&id) == Some(&info)
                {
                    let _ = access.remove_notifications(Some(&id));
                }
            }
        }
    });
}
