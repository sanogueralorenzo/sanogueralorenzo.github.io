use super::{
    Slack,
    jobs::{Status, Submission},
    message,
};
use crate::server::{ApiResult, decode, fail, ok};
use axum::{
    http::{Method, StatusCode},
    response::Response,
};
use serde::{Deserialize, Serialize};

#[derive(Serialize)]
struct Ack {
    ok: bool,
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

pub(crate) fn request(
    slack: Option<&Slack>,
    method: Method,
    endpoint: &str,
    body: &[u8],
) -> ApiResult<Response> {
    if method == Method::GET && endpoint == "status" {
        return Ok(ok(Ack {
            ok: slack.is_some(),
        }));
    }
    let runtime = &slack
        .ok_or((StatusCode::NOT_FOUND, "Slack is not configured"))?
        .runtime;
    if method == Method::GET
        && let Some(job) = endpoint.strip_prefix("jobs/")
    {
        #[derive(Serialize)]
        struct Snapshot<'a> {
            job: &'a str,
            #[serde(flatten)]
            state: Status,
        }
        let state = runtime
            .status(id(job)?)
            .ok_or((StatusCode::NOT_FOUND, "Unknown job"))?;
        return Ok(ok(Snapshot { job, state }));
    }
    if method != Method::POST {
        return Err((StatusCode::NOT_FOUND, "Unknown endpoint"));
    }
    match endpoint {
        "run" => runtime.submit(decode(body)?).map(ok),
        "history" => runtime.history(decode(body)?).map(ok),
        "recover" => {
            let Scope { team, user } = decode(body)?;
            Ok(ok(Recovery {
                requests: runtime.recover(&team, &user),
            }))
        }
        "claim" => {
            let Claim { job } = decode(body)?;
            Ok(ok(runtime.claim(id(&job)?)))
        }
        "delivered" => {
            let Delivery { job, ts } = decode(body)?;
            if !message::timestamp(&ts) {
                return Err(fail("Invalid reply timestamp"));
            }
            Ok(ok(Ack {
                ok: runtime.delivered(id(&job)?, &ts),
            }))
        }
        "cleaned" => {
            let Cleanup { submission } = decode(body)?;
            Ok(ok(Ack {
                ok: runtime.cleaned(id(&submission)?),
            }))
        }
        _ => return Err((StatusCode::NOT_FOUND, "Unknown endpoint")),
    }
    .map_err(|message| {
        if message == "Bridge is stopping" {
            (StatusCode::INTERNAL_SERVER_ERROR, "Local bridge failed")
        } else {
            fail("Invalid request or configuration")
        }
    })
}
