pub mod config;
mod conversation;
pub(crate) mod events;
mod runtime;
mod storage;
mod worktree;

use crate::{
    agent::{Commands, errors::HookError},
    server::{Ack, ApiResult, decode, fail, ok},
};
use axum::{
    http::{Method, StatusCode},
    response::Response,
};
use config::Config;
use runtime::Runtime;
use serde::{Deserialize, Serialize};
use std::{fs, os::unix::fs::PermissionsExt, path::Path, sync::Arc};
use storage::{Status, Submission};
use tokio::sync::broadcast;

#[derive(Serialize)]
pub struct Health {
    error: Option<HookError>,
}
#[derive(Serialize)]
struct History {
    after: Option<String>,
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Scope {
    team: String,
    user: String,
}
#[derive(Serialize)]
struct Recovery {
    requests: Vec<Submission>,
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Claim {
    job: String,
}
#[derive(Serialize)]
struct Claimed {
    claimed: bool,
    #[serde(skip_serializing_if = "std::ops::Not::not")]
    cancelled: bool,
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Delivery {
    job: String,
    ts: String,
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Cleanup {
    submission: String,
}

fn id(value: &str) -> ApiResult<&str> {
    if value.len() == 64
        && value
            .bytes()
            .all(|b| b.is_ascii_digit() || (b'a'..=b'f').contains(&b))
    {
        Ok(value)
    } else {
        Err(fail("Invalid ID"))
    }
}

pub struct Slack {
    runtime: Arc<Runtime>,
}
impl Slack {
    pub fn new(home: &Path, commands: Commands) -> Result<Option<Self>, String> {
        let Some(config) = Config::load(home, commands)? else {
            return Ok(None);
        };
        let folder = home.join("integrations/slack");
        let runtime = Runtime::new(config, &folder, home.join("worktrees/slack"))?;
        for (path, mode) in [(&folder, 0o700), (&folder.join("sessions.sqlite3"), 0o600)] {
            fs::set_permissions(path, fs::Permissions::from_mode(mode))
                .map_err(|_| "Cannot secure Slack state")?;
        }
        Ok(Some(Self { runtime }))
    }
    pub fn keywords(&self) -> Vec<&String> {
        self.runtime.config.commands.keys().collect()
    }
    pub fn health(&self) -> Health {
        Health {
            error: self.runtime.last_error(),
        }
    }
    pub fn events(&self) -> broadcast::Receiver<String> {
        self.runtime.events.subscribe()
    }
    pub async fn close(&self) {
        self.runtime.close().await;
    }
    pub fn request(&self, method: Method, path: &str, body: &[u8]) -> ApiResult<Response> {
        let runtime = &self.runtime;
        if method == Method::GET
            && let Some(job) = path.strip_prefix("/jobs/")
        {
            #[derive(Serialize)]
            struct Snapshot<'a> {
                job: &'a str,
                #[serde(flatten)]
                state: Status,
            }
            let state = runtime
                .status(id(job)?)
                .map_err(|_| {
                    (
                        StatusCode::INTERNAL_SERVER_ERROR,
                        "Local bridge storage failed",
                    )
                })?
                .ok_or((StatusCode::NOT_FOUND, "Unknown job"))?;
            return Ok(ok(Snapshot { job, state }));
        }
        if method != Method::POST {
            return Err((StatusCode::NOT_FOUND, "Unknown endpoint"));
        }
        match path {
            "/run" => runtime.submit(decode(body)?).map(ok),
            "/history" => runtime
                .history(decode(body)?)
                .map(|after| ok(History { after })),
            "/recover" => {
                let Scope { team, user } = decode(body)?;
                runtime
                    .recover(&team, &user)
                    .map(|requests| ok(Recovery { requests }))
            }
            "/claim" => {
                let Claim { job } = decode(body)?;
                runtime.claim(id(&job)?).map(ok)
            }
            "/delivered" => {
                let Delivery { job, ts } = decode(body)?;
                if !config::timestamp(&ts) {
                    return Err(fail("Invalid reply timestamp"));
                }
                runtime
                    .delivered(id(&job)?, &ts)
                    .map(|accepted| ok(Ack { ok: accepted }))
            }
            "/cleaned" => {
                let Cleanup { submission } = decode(body)?;
                runtime
                    .cleaned(id(&submission)?)
                    .map(|accepted| ok(Ack { ok: accepted }))
            }
            _ => return Err((StatusCode::NOT_FOUND, "Unknown endpoint")),
        }
        .map_err(|message| {
            if message.starts_with("Local bridge") || message == "Bridge is stopping" {
                (StatusCode::INTERNAL_SERVER_ERROR, "Local bridge failed")
            } else {
                fail("Invalid request or configuration")
            }
        })
    }
}
