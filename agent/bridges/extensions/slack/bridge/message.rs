use regex::Regex;
use serde::Deserialize;
use sha2::{Digest, Sha256};
use std::{path::PathBuf, sync::LazyLock};

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
pub struct Message {
    pub ts: String,
    pub user: String,
    pub text: String,
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
pub struct Event {
    pub team: String,
    pub user: String,
    pub channel: String,
    pub ts: String,
    pub thread_ts: String,
    pub text: String,
    pub messages: Vec<Message>,
    pub history_after: Option<String>,
}

pub struct Request {
    pub event: Event,
    pub thread: String,
    pub project: Option<PathBuf>,
}

pub fn timestamp(text: &str) -> bool {
    static TS: LazyLock<Regex> =
        LazyLock::new(|| Regex::new(r"\A[0-9]{1,15}\.[0-9]{1,6}\z").unwrap());
    TS.is_match(text)
}
impl Event {
    pub fn validate(&self) -> Result<(), String> {
        static TEAM: LazyLock<Regex> =
            LazyLock::new(|| Regex::new(r"\A[A-Z][A-Z0-9]{1,30}\z").unwrap());
        static USER: LazyLock<Regex> =
            LazyLock::new(|| Regex::new(r"\A[UW][A-Z0-9]{1,30}\z").unwrap());
        static CHANNEL: LazyLock<Regex> =
            LazyLock::new(|| Regex::new(r"\A[CDG][A-Z0-9]{1,30}\z").unwrap());
        if !TEAM.is_match(&self.team)
            || !USER.is_match(&self.user)
            || !CHANNEL.is_match(&self.channel)
            || !timestamp(&self.ts)
            || !timestamp(&self.thread_ts)
            || self.history_after.as_ref().is_some_and(|ts| !timestamp(ts))
            || self.messages.len() > 1000
            || self
                .messages
                .iter()
                .any(|m| !timestamp(&m.ts) || m.text.chars().count() > 12000)
        {
            return Err("Invalid message envelope".into());
        }
        Ok(())
    }

    pub fn thread_key(&self) -> String {
        serde_json::to_string(&[&self.team, &self.user, &self.channel, &self.thread_ts]).unwrap()
    }

    pub fn job_id(&self) -> String {
        let key = serde_json::to_vec(&[&self.team, &self.user, &self.channel, &self.ts]).unwrap();
        format!("{:x}", Sha256::digest(key))
    }
}

pub(super) fn timestamp_key(ts: &str) -> [u8; 21] {
    let (seconds, fraction) = ts.split_once('.').unwrap();
    let mut key = [b'0'; 21];
    key[15 - seconds.len()..15].copy_from_slice(seconds.as_bytes());
    key[15..15 + fraction.len()].copy_from_slice(fraction.as_bytes());
    key
}
