use super::{Github, api};
use crate::server::{ApiResult, decode, ok};
use axum::{
    http::{Method, StatusCode},
    response::Response,
};
use serde::Serialize;

#[derive(Serialize)]
struct Status {
    ready: bool,
    detail: &'static str,
}

#[derive(Serialize)]
struct Publication {
    accepted: bool,
}

pub(crate) async fn request(
    github: Option<&Github>,
    method: Method,
    endpoint: &str,
    body: &[u8],
) -> ApiResult<Response> {
    match (method, endpoint) {
        (Method::GET, "status") => {
            let (ready, detail) = match github {
                Some(_) if api::login_ready().await => (true, "Ready"),
                Some(_) => (
                    false,
                    "GitHub login could not be verified. Run gh auth status.",
                ),
                None => (false, "Configure a GitHub repository to get started."),
            };
            Ok(ok(Status { ready, detail }))
        }
        (Method::POST, "published") => {
            let accepted = match github {
                Some(github) => github.submit(decode(body)?)?,
                None => false,
            };
            Ok(ok(Publication { accepted }))
        }
        _ => Err((StatusCode::NOT_FOUND, "Unknown hook")),
    }
}
