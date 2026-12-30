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
        parse_native_session_url(self.chat_url.as_deref()?).map(|(author, _)| author)
    }

    pub fn native_session(&self) -> Option<&str> {
        let (_, id) = parse_native_session_url(self.chat_url.as_deref()?)?;
        (id == self.session).then_some(id)
    }
}

pub fn parse_native_session_url(url: &str) -> Option<(&'static str, &str)> {
    let (author, id) = if let Some(id) = url.strip_prefix("codex://threads/") {
        ("Codex", id)
    } else {
        ("Claude", url.strip_prefix("claude://resume?session=")?)
    };
    SESSION_UUID.is_match(id).then_some((author, id))
}

pub(super) fn valid_chat_url(url: &str, session: &str) -> bool {
    url.len() <= 2048
        && !url
            .chars()
            .any(|c| c.is_whitespace() || c.is_control() || "()[]<>\\\"".contains(c))
        && match parse_native_session_url(url) {
            Some((author, id)) => {
                id == session || (author == "Codex" && !SESSION_UUID.is_match(session))
            }
            None => url.parse::<Uri>().is_ok_and(|uri| {
                matches!(uri.scheme_str(), Some("http" | "https")) && uri.authority().is_some()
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
