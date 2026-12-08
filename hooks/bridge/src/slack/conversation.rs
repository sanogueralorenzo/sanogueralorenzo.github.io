use super::{
    config::{Command, timestamp},
    errors::{HookError, WorkResult},
    process::Reply,
    storage::{ReplyReceipt, Request, Session, Storage, storage_json},
};
use std::{
    borrow::Cow,
    collections::{HashMap, HashSet},
    path::{Path, PathBuf},
};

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
    let (author, id) = if let Some(id) = url.strip_prefix("codex://threads/") {
        ("Codex", id)
    } else {
        ("Claude", url.strip_prefix("claude://resume?session=")?)
    };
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
        default: &Path,
    ) -> Result<Self, String> {
        let latest = storage.latest_session(thread)?;
        let workspace = project
            .map(Path::to_path_buf)
            .or_else(|| latest.as_ref().map(|s| s.workspace.clone()))
            .unwrap_or_else(|| default.to_path_buf());
        let command_key = storage_json(&serde_json::to_value(command).unwrap());
        Ok(Self {
            saved: storage.session(thread, &command_key, &workspace)?,
            workspace,
            command_key,
            answered: latest.is_some_and(|session| session.answered),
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
        let after = checkpoint
            .map(|ts| ts.parse::<f64>().unwrap())
            .unwrap_or(0.0);
        if input
            .event
            .history_after
            .as_ref()
            .is_some_and(|s| s.parse::<f64>().unwrap() > after)
        {
            return Err(HookError::new("context_changed"));
        }
        let end = input.event.ts.parse::<f64>().unwrap();
        let session = self.resume().map(|s| s.session_id.as_str());
        let context = input
            .event
            .messages
            .iter()
            .filter_map(|m| {
                let ts = m.ts.parse::<f64>().unwrap();
                if ts <= after || ts > end || m.ts == input.event.ts {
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
                    Some(author) => format!("{author}: {}", reply_text(&m.text)),
                    None => format!("{speaker}: {}", m.text),
                })
            })
            .collect::<Vec<_>>()
            .join("\n");
        let mut prompt = String::new();
        if checkpoint.is_none() {
            prompt.push_str("You’re replying in a Slack thread. Answer the latest request. Use any quoted messages as background. Reply in concise Markdown, up to 12,000 characters.\n\n");
        }
        if !context.is_empty() {
            prompt.push_str("Slack thread context:\n> ");
            prompt.push_str(&context.replace('\n', "\n> "));
            prompt.push_str("\n\n");
        }
        if !prompt.is_empty() {
            prompt.push_str("Request:\n");
        }
        prompt.push_str(&input.request);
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
        if session.context_ts.parse::<f64>().unwrap_or(0.0) <= ts.parse::<f64>().unwrap() {
            session.context_ts = ts.into();
        }
        session.answered = true;
        session
    }
    pub fn answer(&self, reply: Reply) -> String {
        let author = reply.author();
        let Some(url) = reply.chat_url else {
            return reply.answer;
        };
        if let Some(name) = author {
            let body = reply.answer.replace('\n', "\n> ");
            let mut quoted = format!("> [{name} ↗]({url})\n>\n> {body}");
            let mut units = 0;
            if let Some((end, _)) = quoted.char_indices().find(|(_, ch)| {
                units += ch.len_utf16();
                units > 12000
            }) {
                quoted.truncate(end);
            }
            return quoted;
        }
        if self.answered {
            return reply.answer;
        }
        let link = format!("[chat]({url})");
        let answer: String = reply
            .answer
            .chars()
            .take(12000 - link.chars().count() - 2)
            .collect();
        format!("{}\n\n{link}", answer.trim_end())
    }
}
