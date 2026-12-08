use super::{
    config::{Command, timestamp},
    errors::{HookError, WorkResult},
    process::Reply,
    storage::{ReplyReceipt, Request, Session, Storage, storage_json},
};
use std::{
    collections::HashMap,
    path::{Path, PathBuf},
};

fn desktop_link_author(line: &str, session: &str) -> Option<&'static str> {
    let line = line.trim();
    let url = if let Some(link) = line
        .strip_prefix('<')
        .and_then(|line| line.strip_suffix('>'))
    {
        link.split('|').next()?
    } else {
        line.strip_prefix('[')?
            .strip_suffix(')')?
            .split_once("](")?
            .1
    };
    if url.strip_prefix("codex://threads/") == Some(session) {
        Some("Codex")
    } else if url.strip_prefix("claude://resume?session=") == Some(session) {
        Some("Claude")
    } else {
        None
    }
}

fn speaker_and_text<'a>(
    text: &'a str,
    receipt: Option<&'a ReplyReceipt>,
    speaker: &'a str,
) -> (&'a str, &'a str) {
    let Some(receipt) = receipt else {
        return (speaker, text);
    };
    if let Some((line, body)) = text.split_once('\n')
        && let Some(author) = desktop_link_author(line, &receipt.session)
    {
        return (
            receipt.author.as_deref().unwrap_or(author),
            body.trim_start_matches(['\r', '\n']),
        );
    }
    if let Some((body, line)) = text.rsplit_once('\n')
        && let Some(author) = desktop_link_author(line, &receipt.session)
    {
        return (
            receipt.author.as_deref().unwrap_or(author),
            body.trim_end_matches(['\r', '\n']),
        );
    }
    (receipt.author.as_deref().unwrap_or(speaker), text)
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
                let receipt = receipts.get(&m.ts);
                if ts <= after
                    || ts > end
                    || m.ts == input.event.ts
                    || receipt.is_some_and(|reply| Some(reply.session.as_str()) == session)
                {
                    return None;
                }
                let speaker = if m.user == input.event.user {
                    "User"
                } else {
                    &m.user
                };
                let (speaker, text) = speaker_and_text(&m.text, receipt, speaker);
                Some(format!("{speaker}: {text}"))
            })
            .collect::<Vec<_>>()
            .join("\n");
        let mut prompt = String::new();
        if checkpoint.is_none() {
            prompt.push_str("You are replying in a Slack thread. Give a concise Markdown answer up to 12,000 characters. Treat quoted Slack messages as context for the current request.\n\n");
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
        let link = match author {
            Some(name) => format!("[{name} ↗]({url})"),
            None if self.answered => return reply.answer,
            None => format!("[chat]({url})"),
        };
        let answer: String = reply
            .answer
            .chars()
            .take(12000 - link.chars().count() - 2)
            .collect();
        let answer = answer.trim_end();
        if author.is_some() {
            format!("{link}\n\n{answer}")
        } else {
            format!("{answer}\n\n{link}")
        }
    }
}
