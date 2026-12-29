use super::{
    config::timestamp,
    storage::{ReplyReceipt, Request, Session, Storage, timestamp_key},
};
use crate::agent::{
    Command,
    errors::{HookError, WorkResult},
    format_prompt,
    reply::{Reply, parse_native_session_url, quote_reply},
};
use regex::Regex;
use std::{
    borrow::Cow,
    collections::{HashMap, HashSet},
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

fn linked_reply<'a>(text: &'a str, sessions: &HashSet<String>) -> Option<(&'static str, &'a str)> {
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
    sessions.contains(id).then_some((author, id))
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

pub struct Conversation {
    pub workspace: PathBuf,
    command_key: String,
    saved: Option<Session>,
    answered: bool,
}
impl Conversation {
    pub fn select(
        storage: &Storage,
        thread: &str,
        command: &Command,
        project: Option<&Path>,
    ) -> Result<Self, String> {
        let latest = storage.latest_session(thread)?;
        let workspace = project
            .map(Path::to_path_buf)
            .or_else(|| latest.as_ref().map(|s| s.workspace.clone()))
            .ok_or("Missing Slack project")?;
        let command_key = serde_json::to_string(command).unwrap();
        let answered = latest.as_ref().is_some_and(|session| session.answered);
        let saved = match latest {
            None => None,
            Some(session)
                if session.command_key == command_key && session.workspace == workspace =>
            {
                Some(session)
            }
            _ => storage.session(thread, &command_key, &workspace)?,
        };
        Ok(Self {
            saved,
            workspace,
            command_key,
            answered,
        })
    }
    pub fn resume(&self) -> Option<&Session> {
        self.saved.as_ref()
    }
    pub fn history_after(&self) -> Option<&str> {
        self.resume()
            .map(|s| s.context_ts.as_str())
            .filter(|ts| timestamp(ts))
    }
    pub fn prompt(
        &self,
        input: &Request,
        receipts: &HashMap<String, ReplyReceipt>,
        sessions: &HashSet<String>,
    ) -> WorkResult<String> {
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
        let session = self.resume().map(|s| s.session_id.as_str());
        let context = input.event.messages.iter().filter_map(|m| {
            let ts = timestamp_key(&m.ts);
            if ts <= after || ts >= end {
                return None;
            }
            let receipt = receipts.get(&m.ts);
            let linked = if receipt.is_none() && m.user == input.event.user {
                linked_reply(&m.text, sessions)
            } else {
                None
            };
            let author = receipt
                .and_then(|reply| reply.author.as_deref())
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
        let mut prompt = String::new();
        if checkpoint.is_none() {
            prompt.push_str("You’re replying in a Slack thread. Answer the latest request. Use any quoted messages as background. Reply in concise Markdown, up to 12,000 characters.\n\n");
        }
        let prompt = format_prompt(prompt, "Slack thread context:", context, &input.event.text);
        if prompt.len() > 256 * 1024 {
            return Err(HookError::new("context_limit"));
        }
        Ok(prompt)
    }
    pub fn checkpoint(&self, session_id: &str) -> Session {
        Session {
            command_key: self.command_key.clone(),
            workspace: self.workspace.clone(),
            session_id: session_id.into(),
            context_ts: self
                .resume()
                .map(|s| s.context_ts.as_str())
                .unwrap_or("0")
                .into(),
            answered: self.answered,
        }
    }
    pub fn completed(&self, session_id: &str, ts: &str) -> Session {
        let mut session = self.checkpoint(session_id);
        if self
            .history_after()
            .is_none_or(|after| timestamp_key(after) <= timestamp_key(ts))
        {
            session.context_ts = ts.into();
        }
        session.answered = true;
        session
    }
    pub fn answer(&self, reply: Reply) -> String {
        let mut answer = match (reply.author(), reply.chat_url) {
            (Some(name), Some(url)) => quote_reply(&format!("[{name} ↗]({url})"), &reply.answer),
            (None, Some(url)) if !self.answered => {
                let link = format!("\n\n[chat]({url})");
                let mut answer = reply.answer;
                truncate(&mut answer, 12000 - link.encode_utf16().count());
                answer.push_str(&link);
                return answer;
            }
            _ => reply.answer,
        };
        truncate(&mut answer, 12000);
        answer
    }
}

fn truncate(answer: &mut String, limit: usize) {
    if answer.len() <= limit {
        return;
    }
    let mut units = 0;
    if let Some((end, _)) = answer.char_indices().find(|(_, ch)| {
        units += ch.len_utf16();
        units > limit
    }) {
        answer.truncate(end);
    }
}
