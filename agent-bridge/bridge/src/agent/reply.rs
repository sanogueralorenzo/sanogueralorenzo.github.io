use axum::http::Uri;
use regex::Regex;
use std::sync::LazyLock;

static SESSION_UUID: LazyLock<Regex> =
    LazyLock::new(|| Regex::new(r"(?i)\A[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}\z").unwrap());

#[derive(serde::Deserialize)]
pub struct Reply {
    #[serde(rename = "session_id")]
    pub session: String,
    pub answer: String,
    pub chat_url: Option<String>,
}

impl Reply {
    pub fn author(&self) -> Option<&'static str> {
        match self.chat_url.as_deref()?.split_once("://")?.0 {
            "codex" => Some("Codex"),
            "claude" => Some("Claude"),
            _ => None,
        }
    }

    pub fn native_session(&self) -> Option<&str> {
        let (_, id) = parse_native_session_url(self.chat_url.as_deref()?)?;
        (id == self.session && SESSION_UUID.is_match(id)).then_some(id)
    }
}

pub fn parse_native_session_url(url: &str) -> Option<(&'static str, &str)> {
    if let Some(id) = url.strip_prefix("codex://threads/") {
        Some(("Codex", id))
    } else {
        url.strip_prefix("claude://resume?session=")
            .map(|id| ("Claude", id))
    }
}

pub(super) fn valid_chat_url(url: &str, session: &str) -> bool {
    url.len() <= 2048
        && !url
            .chars()
            .any(|c| c.is_whitespace() || c.is_control() || "()[]<>\\\"".contains(c))
        && match parse_native_session_url(url) {
            Some(("Claude", id)) => id == session && SESSION_UUID.is_match(id),
            _ => url.parse::<Uri>().is_ok_and(|uri| {
                matches!(uri.scheme_str(), Some("http" | "https" | "codex"))
                    && uri.authority().is_some()
            }),
        }
}

pub fn quote_reply(header: &str, answer: &str) -> String {
    let mut body = String::with_capacity(header.len() + answer.len() + 16);
    body.push_str("> ");
    body.push_str(header);
    body.push_str("\n>\n> ");
    super::push_quoted(&mut body, answer);
    body
}
