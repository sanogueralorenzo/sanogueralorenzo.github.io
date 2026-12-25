use axum::http::Uri;
use regex::Regex;
use std::sync::LazyLock;

static SESSION_UUID: LazyLock<Regex> =
    LazyLock::new(|| Regex::new(r"(?i)\A[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}\z").unwrap());

pub struct Reply {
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
    let body = answer.replace('\n', "\n> ");
    format!("> {header}\n>\n> {body}")
}
