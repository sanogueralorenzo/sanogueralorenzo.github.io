use super::{
    message::{Request, timestamp_key},
    session::{Session, Sessions},
};
use crate::agent::{
    Command,
    errors::{HookError, WorkResult},
    format_prompt,
    reply::{Reply, parse_native_session_url, quote_reply},
};
use crate::git::Worktree;
use regex::Regex;
use std::{
    borrow::Cow,
    path::{Path, PathBuf},
    sync::LazyLock,
};

pub fn title(request: &str) -> String {
    static LABEL: LazyLock<Regex> =
        LazyLock::new(|| Regex::new(r"(?i)<(?:https?://|mailto:)[^>|]+\|([^>]+)>").unwrap());
    static LINK: LazyLock<Regex> = LazyLock::new(|| {
        Regex::new(r"(?i)\s*<?(?:[a-z][a-z0-9+.-]*://|mailto:|www\.)[^\s<>]*[^\s<>.,!?:;]>?")
            .unwrap()
    });
    let labeled = LABEL.replace_all(request, "$1");
    let text = LINK.replace_all(&labeled, "");
    let text = text.trim_start_matches(|c: char| c.is_whitespace() || ".,!?:;".contains(c));
    let mut title = String::from("Slack:");
    for word in text.split_whitespace() {
        title.push(' ');
        title.push_str(word);
        if title.chars().count() > 80 {
            let preview: String = title.chars().take(79).collect();
            let boundary = preview.rfind(' ').filter(|&i| i > "Slack:".len());
            title.truncate(boundary.unwrap_or(preview.len()));
            title.push('…');
            break;
        }
        if word
            .trim_end_matches(['"', '”', '’', ')'])
            .ends_with(['.', '!', '?', '。', '！', '？'])
        {
            break;
        }
    }
    if title == "Slack:" {
        title.push_str(" Shared link");
    }
    title
}

fn linked_reply<'a>(text: &'a str, sessions: &[Session]) -> Option<(&'static str, &'a str)> {
    let (header, _) = text.strip_prefix('>')?.split_once('\n')?;
    let header = header.trim_start_matches('>').trim();
    let url = if let Some(link) = header
        .strip_prefix('<')
        .and_then(|link| link.strip_suffix('>'))
    {
        link.split_once('|')?.0
    } else {
        header
            .strip_prefix('[')?
            .strip_suffix(')')?
            .split_once("](")?
            .1
    };
    let (author, id) = parse_native_session_url(url)?;
    sessions
        .iter()
        .any(|s| s.session_id == id)
        .then_some((author, id))
}

fn reply_text(text: &str) -> Cow<'_, str> {
    let Some((_, body)) = text
        .strip_prefix('>')
        .and_then(|text| text.split_once('\n'))
    else {
        return text.into();
    };
    let body = body
        .lines()
        .map(|line| {
            line.strip_prefix('>')
                .map_or(line, |quoted| quoted.strip_prefix(' ').unwrap_or(quoted))
        })
        .skip_while(|line| line.is_empty())
        .collect::<Vec<_>>()
        .join("\n");
    body.into()
}

pub struct Answer {
    pub text: String,
    pub author: Option<&'static str>,
}

pub struct Conversation {
    pub workspace: PathBuf,
    command: Command,
    session_id: Option<String>,
    context_ts: Option<String>,
    answered: bool,
}
impl Conversation {
    pub fn select(
        sessions: &[Session],
        command: &Command,
        project: Option<&Path>,
    ) -> Result<Self, String> {
        let workspace = project
            .or_else(|| sessions.last().map(|s| s.workspace.as_path()))
            .ok_or("Missing Slack project")?;
        let saved = sessions
            .iter()
            .find(|s| s.command == *command && s.workspace == workspace);
        Ok(Self {
            session_id: saved.map(|s| s.session_id.clone()),
            context_ts: saved.and_then(|s| s.context_ts.clone()),
            workspace: workspace.to_path_buf(),
            command: command.clone(),
            answered: sessions.last().is_some_and(|s| s.answered),
        })
    }
    pub fn resume(&self) -> Option<&str> {
        self.session_id.as_deref()
    }
    pub fn history_after(&self) -> Option<&str> {
        self.context_ts.as_deref()
    }
    pub fn prompt(&self, input: &Request, sessions: &Sessions) -> WorkResult<String> {
        if !self.workspace.is_dir() {
            return Err(HookError::new("workspace_missing"));
        }
        let checkpoint = self.history_after();
        let after = timestamp_key(checkpoint.unwrap_or("0.0"));
        if input
            .event
            .history_after
            .as_ref()
            .is_some_and(|s| timestamp_key(s) > after)
        {
            return Err(HookError::new("context_changed"));
        }
        let end = timestamp_key(&input.event.ts);
        let session = self.resume();
        let receipts = if input.event.messages.is_empty() {
            Default::default()
        } else {
            sessions.receipts(&input.thread)
        };
        let thread = sessions.for_thread(&input.thread);
        let context = input.event.messages.iter().filter_map(|m| {
            let ts = timestamp_key(&m.ts);
            if ts <= after || ts >= end {
                return None;
            }
            let receipt = receipts.get(m.ts.as_str());
            let linked = if receipt.is_none() && m.user == input.event.user {
                linked_reply(&m.text, thread)
            } else {
                None
            };
            let author = receipt
                .and_then(|reply| reply.author)
                .or(linked.map(|(author, _)| author));
            let reply_session = receipt
                .map(|reply| reply.session.as_str())
                .or(linked.map(|(_, id)| id));
            if reply_session.is_some() && reply_session == session {
                return None;
            }
            let speaker = if m.user == input.event.user {
                "User"
            } else {
                &m.user
            };
            Some(match author {
                Some(author) => (author, reply_text(&m.text)),
                None => (speaker, Cow::Borrowed(m.text.as_str())),
            })
        });
        let intro = if checkpoint.is_none() {
            "You’re replying in a Slack thread. Answer the latest request. Use any quoted messages as background. Reply in concise Markdown, up to 12,000 characters.\n\n"
        } else {
            ""
        };
        let prompt = format_prompt(
            intro.into(),
            "Slack thread context:",
            context,
            &input.event.text,
        );
        if prompt.len() > 256 * 1024 {
            return Err(HookError::new("context_limit"));
        }
        Ok(prompt)
    }
    pub fn session(&self, id: &str, answered_at: Option<&str>) -> Session {
        let context_ts = self
            .history_after()
            .into_iter()
            .chain(answered_at)
            .max_by_key(|ts| timestamp_key(ts));
        Session {
            command: self.command.clone(),
            workspace: self.workspace.clone(),
            session_id: id.into(),
            context_ts: context_ts.map(str::to_owned),
            answered: self.answered || answered_at.is_some(),
        }
    }
    pub fn answer(&self, reply: Reply, worktree: &Worktree) -> Answer {
        let author = reply.author();
        let body = worktree.with_warning(reply.answer);
        let text = match (author, reply.chat_url) {
            (Some(name), Some(url)) => {
                let quoted = quote_reply(&format!("[{name} ↗]({url})"), &body);
                truncate(quoted, 12000)
            }
            (None, Some(url)) if !self.answered => {
                let link = format!("\n\n[chat]({url})");
                truncate(body, 12000 - link.encode_utf16().count()) + &link
            }
            _ => truncate(body, 12000),
        };
        Answer { text, author }
    }
}

fn truncate(mut answer: String, limit: usize) -> String {
    if answer.len() <= limit {
        return answer;
    }
    let mut units = 0;
    if let Some((end, _)) = answer.char_indices().find(|(_, ch)| {
        units += ch.len_utf16();
        units > limit
    }) {
        answer.truncate(end);
    }
    answer
}
