use super::config::Event;
use crate::agent::errors::HookError;
use rusqlite::{Connection, OptionalExtension, Params, params};
use serde::Serialize;
use sha2::{Digest, Sha256};
use std::{
    collections::{HashMap, HashSet},
    path::{Path, PathBuf},
    sync::Arc,
};

fn error(_: rusqlite::Error) -> String {
    "Local bridge storage failed".into()
}

pub(super) fn timestamp_key(ts: &str) -> [u8; 21] {
    let (seconds, fraction) = ts.split_once('.').unwrap();
    let mut key = [b'0'; 21];
    key[15 - seconds.len()..15].copy_from_slice(seconds.as_bytes());
    key[15..15 + fraction.len()].copy_from_slice(fraction.as_bytes());
    key
}

pub struct Request {
    pub event: Event,
    pub thread: String,
    pub project: Option<PathBuf>,
}
pub struct Session {
    pub command_key: String,
    pub workspace: PathBuf,
    pub session_id: String,
    pub context_ts: String,
    pub answered: bool,
}
pub struct Job {
    pub id: String,
    pub keyword: String,
    pub input: Arc<Request>,
}
#[derive(Serialize)]
pub struct ReplyTarget {
    pub channel: String,
    pub ts: String,
    pub thread_ts: String,
}
#[derive(Serialize)]
pub struct Submission {
    pub id: String,
    pub jobs: Vec<String>,
    pub event: ReplyTarget,
    pub stop: bool,
    pub pending: bool,
}
pub struct ReplyReceipt {
    pub session: String,
    pub author: Option<String>,
}
#[derive(Serialize)]
#[serde(tag = "status", rename_all = "lowercase")]
pub enum Status {
    Queued,
    Running,
    Ready { answer: String },
    Failed { keyword: String, error: HookError },
    Sending,
    Delivered,
    Cancelled,
}
pub struct Storage {
    db: Connection,
}
impl Storage {
    pub fn open(folder: &Path) -> Result<Self, String> {
        let db = Connection::open(folder.join("sessions.sqlite3")).map_err(error)?;
        db.execute_batch(
            "PRAGMA temp_store=MEMORY;
             PRAGMA foreign_keys=ON;
             CREATE TABLE IF NOT EXISTS sessions (
                 thread TEXT NOT NULL, command TEXT NOT NULL, workspace TEXT NOT NULL,
                 session TEXT, context_ts TEXT, answered INTEGER NOT NULL DEFAULT 0,
                 PRIMARY KEY(thread, command, workspace)
             );
             CREATE TABLE IF NOT EXISTS request_prefixes (
                 fingerprint BLOB PRIMARY KEY, prefix_bytes INTEGER NOT NULL
             );
             CREATE TEMP TABLE submissions (
                 id TEXT PRIMARY KEY, thread TEXT NOT NULL, channel TEXT NOT NULL, ts TEXT NOT NULL,
                 ts_key BLOB NOT NULL, thread_ts TEXT NOT NULL, stop INTEGER NOT NULL, pending INTEGER NOT NULL
             );
             CREATE INDEX temp.submissions_by_thread ON submissions(thread,ts_key);
             CREATE INDEX temp.pending ON submissions(pending) WHERE pending=1;
             CREATE TEMP TABLE jobs (
                 id TEXT PRIMARY KEY, submission TEXT NOT NULL REFERENCES submissions(id) ON DELETE CASCADE,
                 keyword TEXT NOT NULL, status TEXT NOT NULL, project TEXT, answer TEXT,
                 error_code TEXT, error_provider TEXT, session TEXT, author TEXT, claimed_at INTEGER
             );
             CREATE INDEX temp.jobs_by_submission ON jobs(submission);
             CREATE INDEX temp.active_jobs ON jobs(status) WHERE status IN ('queued','running','ready','failed');
             CREATE TEMP TABLE replies (thread TEXT, ts TEXT, session TEXT, author TEXT, PRIMARY KEY(thread, ts));
             CREATE TEMP TABLE stops (thread TEXT NOT NULL, keyword TEXT NOT NULL, ts BLOB NOT NULL, PRIMARY KEY(thread, keyword));",
        ).map_err(error)?;
        Ok(Self { db })
    }
    fn submissions(&self, condition: &str, args: impl Params) -> Result<Vec<Submission>, String> {
        let mut statement = self.db.prepare_cached(&format!(
            "SELECT s.id,s.channel,s.ts,s.thread_ts,s.stop,s.pending,group_concat(j.id ORDER BY j.rowid)
             FROM submissions s JOIN jobs j ON j.submission=s.id
             WHERE {condition} GROUP BY s.rowid ORDER BY s.rowid"
        )).map_err(error)?;
        statement
            .query_map(args, |row| {
                Ok(Submission {
                    id: row.get(0)?,
                    jobs: row
                        .get::<_, String>(6)?
                        .split(',')
                        .map(str::to_owned)
                        .collect(),
                    event: ReplyTarget {
                        channel: row.get(1)?,
                        ts: row.get(2)?,
                        thread_ts: row.get(3)?,
                    },
                    stop: row.get(4)?,
                    pending: row.get(5)?,
                })
            })
            .map_err(error)?
            .collect::<Result<_, _>>()
            .map_err(error)
    }

    pub fn submission(&self, id: &str) -> Result<Option<Submission>, String> {
        Ok(self.submissions("s.id=?1", [id])?.pop())
    }

    pub fn recover(&self, team: &str, user: &str) -> Result<Vec<Submission>, String> {
        self.submissions(
            "pending=1 AND json_extract(thread,'$[0]')=?1 AND json_extract(thread,'$[1]')=?2",
            [team, user],
        )
    }

    pub fn pending_project_switch(&self, thread: &str, workspace: &Path) -> Result<bool, String> {
        self.db.query_row(
            "SELECT EXISTS(SELECT 1 FROM jobs j JOIN submissions s ON s.id=j.submission
                           WHERE s.thread=?1 AND j.status IN ('queued','running') AND j.project<>?2)",
            params![thread, workspace.to_string_lossy()], |row| row.get(0),
        ).map_err(error)
    }

    fn read_session(&self, sql: &str, args: impl Params) -> Result<Option<Session>, String> {
        self.db
            .prepare_cached(sql)
            .map_err(error)?
            .query_row(args, |r| {
                Ok(Session {
                    command_key: r.get(0)?,
                    workspace: PathBuf::from(r.get::<_, String>(1)?),
                    session_id: r.get(2)?,
                    context_ts: r.get(3)?,
                    answered: r.get(4)?,
                })
            })
            .optional()
            .map_err(error)
    }
    pub fn has_session(&self, thread: &str) -> Result<bool, String> {
        self.db
            .prepare_cached("SELECT EXISTS(SELECT 1 FROM sessions WHERE thread=?1)")
            .map_err(error)?
            .query_row([thread], |row| row.get(0))
            .map_err(error)
    }
    pub fn latest_session(&self, thread: &str) -> Result<Option<Session>, String> {
        self.read_session(
            "SELECT command,workspace,session,context_ts,answered FROM sessions WHERE thread=?1 ORDER BY rowid DESC LIMIT 1",
            [thread],
        )
    }
    pub fn session(
        &self,
        thread: &str,
        command: &str,
        workspace: &Path,
    ) -> Result<Option<Session>, String> {
        self.read_session(
            "SELECT command,workspace,session,context_ts,answered FROM sessions WHERE thread=?1 AND command=?2 AND workspace=?3",
            params![thread, command, workspace.to_string_lossy()],
        )
    }
    pub fn session_ids(&self, thread: &str) -> Result<HashSet<String>, String> {
        let mut statement = self
            .db
            .prepare_cached("SELECT session FROM sessions WHERE thread=?1 AND session IS NOT NULL")
            .map_err(error)?;
        statement
            .query_map([thread], |row| row.get(0))
            .map_err(error)?
            .collect::<Result<_, _>>()
            .map_err(error)
    }
    pub fn reply_receipts(&self, thread: &str) -> Result<HashMap<String, ReplyReceipt>, String> {
        let mut statement = self
            .db
            .prepare_cached(
                "SELECT ts,session,author FROM replies
                 WHERE thread=?1 AND session IS NOT NULL",
            )
            .map_err(error)?;
        statement
            .query_map([thread], |r| {
                Ok((
                    r.get(0)?,
                    ReplyReceipt {
                        session: r.get(1)?,
                        author: r.get(2)?,
                    },
                ))
            })
            .map_err(error)?
            .collect::<Result<_, _>>()
            .map_err(error)
    }
    pub fn status(&self, job: &str) -> Result<Option<Status>, String> {
        self.db
            .prepare_cached(
                "SELECT status,answer,keyword,error_code,error_provider FROM jobs WHERE id=?1",
            )
            .map_err(error)?
            .query_row([job], |row| {
                Ok(match row.get_ref(0)?.as_str()? {
                    "queued" => Status::Queued,
                    "running" => Status::Running,
                    "sending" => Status::Sending,
                    "delivered" => Status::Delivered,
                    "cancelled" => Status::Cancelled,
                    "ready" => Status::Ready {
                        answer: row.get(1)?,
                    },
                    "failed" => Status::Failed {
                        keyword: row.get(2)?,
                        error: HookError::from_parts(
                            row.get_ref(3)?.as_str()?,
                            row.get_ref(4)?.as_str()?,
                        ),
                    },
                    _ => return Err(rusqlite::Error::InvalidQuery),
                })
            })
            .optional()
            .map_err(error)
    }
    pub fn clean_reaction(&self, id: &str) -> Result<bool, String> {
        self.db.execute(
            "UPDATE submissions SET pending=0 WHERE id=?1
             AND NOT EXISTS (SELECT 1 FROM jobs WHERE submission=?1 AND status IN ('queued','running','ready','failed'))",
            [id],
        ).map(|rows| rows > 0).map_err(error)
    }

    fn prune(db: &Connection) -> Result<(), String> {
        db.execute_batch(
            "DELETE FROM submissions WHERE rowid IN (
                 SELECT rowid FROM submissions s WHERE rowid < (SELECT max(rowid) FROM submissions) AND NOT EXISTS (
                     SELECT 1 FROM jobs j WHERE j.submission=s.id
                     AND (j.status IN ('queued','running','ready','failed') OR j.claimed_at > unixepoch()-60)
                 ) ORDER BY rowid DESC LIMIT -1 OFFSET 512
             );
             DELETE FROM replies WHERE rowid IN (SELECT rowid FROM replies ORDER BY rowid DESC LIMIT -1 OFFSET 512);
             DELETE FROM stops WHERE rowid IN (SELECT rowid FROM stops ORDER BY ts DESC LIMIT -1 OFFSET 512);",
        ).map_err(error)
    }

    fn insert_submission(
        db: &Connection,
        thread: &str,
        submission: &Submission,
    ) -> Result<[u8; 21], String> {
        let key = timestamp_key(&submission.event.ts);
        db.execute(
            "INSERT INTO submissions (id,thread,channel,ts,thread_ts,stop,ts_key,pending) VALUES (?1,?2,?3,?4,?5,?6,?7,1)",
            params![submission.id,thread,submission.event.channel,submission.event.ts,submission.event.thread_ts,submission.stop,key],
        ).map_err(error)?;
        if db.last_insert_rowid() % 64 == 0 {
            Self::prune(db)?;
        }
        Ok(key)
    }

    pub fn mark_requests(&mut self, thread: &str, event: &mut Event) -> Result<(), String> {
        let tx = self.db.transaction().map_err(error)?;
        {
            let mut lookup = tx
                .prepare_cached("SELECT prefix_bytes FROM request_prefixes WHERE fingerprint=?1")
                .map_err(error)?;
            for message in &mut event.messages {
                if message.user == event.user {
                    let key = fingerprint(thread, &message.ts, &message.text);
                    message.prefix_bytes = lookup
                        .query_row([key], |row| row.get(0))
                        .optional()
                        .map_err(error)?
                        .unwrap_or_default();
                }
            }
        }
        tx.commit().map_err(error)
    }

    pub fn admit(
        &mut self,
        thread: &str,
        submission: &mut Submission,
        jobs: Vec<Job>,
        original: &str,
    ) -> Result<Vec<Job>, String> {
        let tx = self.db.transaction().map_err(error)?;
        let cutoff = Self::insert_submission(&tx, thread, submission)?;
        let mut count: i64 = tx
            .query_row(
                "SELECT count(*) FROM jobs WHERE status IN ('queued','running','ready','failed')",
                [],
                |row| row.get(0),
            )
            .map_err(error)?;
        let mut queued = Vec::new();
        for job in jobs {
            let cancelled: bool = tx
                .query_row(
                    "SELECT EXISTS(SELECT 1 FROM stops WHERE thread=?1 AND keyword=?2 AND ts>?3)",
                    params![thread, job.keyword, cutoff],
                    |row| row.get(0),
                )
                .map_err(error)?;
            if !cancelled && count >= 100 {
                return Err("Command queue is full".into());
            }
            tx.execute(
                "INSERT INTO jobs (id,submission,keyword,status,project) VALUES (?1,?2,?3,?4,?5)",
                params![
                    job.id,
                    submission.id,
                    job.keyword,
                    if cancelled { "cancelled" } else { "queued" },
                    job.input.project.as_deref().map(Path::to_string_lossy)
                ],
            )
            .map_err(error)?;
            if !cancelled {
                queued.push(job);
                count += 1;
            }
        }
        if let Some(job) = queued.first() {
            let key = fingerprint(thread, &submission.event.ts, original);
            let prefix_bytes = original.trim_end().len() - job.input.event.text.len();
            tx.execute(
                "INSERT OR REPLACE INTO request_prefixes (fingerprint,prefix_bytes) VALUES (?1,?2)",
                params![key, prefix_bytes as i64],
            )
            .map_err(error)?;
            tx.execute(
                "DELETE FROM request_prefixes WHERE rowid <= last_insert_rowid() - 8192",
                [],
            )
            .map_err(error)?;
        } else {
            tx.execute(
                "UPDATE submissions SET pending=0 WHERE id=?1",
                [&submission.id],
            )
            .map_err(error)?;
            submission.pending = false;
        }
        tx.commit().map_err(error)?;
        Ok(queued)
    }

    pub fn stop(
        &mut self,
        thread: &str,
        submission: &Submission,
        command: &str,
    ) -> Result<HashSet<String>, String> {
        let tx = self.db.transaction().map_err(error)?;
        let cutoff = Self::insert_submission(&tx, thread, submission)?;
        tx.execute(
            "INSERT INTO stops (thread,keyword,ts) VALUES (?1,?2,?3)
             ON CONFLICT(thread,keyword) DO UPDATE SET ts=MAX(stops.ts,excluded.ts)",
            params![thread, command, cutoff],
        )
        .map_err(error)?;
        let stopped = tx
            .prepare_cached(
                "UPDATE jobs SET status='cancelled',answer=NULL,error_code=NULL,error_provider=NULL,author=NULL,session=NULL,project=NULL
                 WHERE keyword=?2 AND status IN ('queued','running','ready','failed')
                 AND submission IN (SELECT id FROM submissions WHERE thread=?1 AND ts_key<?3)
                 RETURNING id",
            )
            .map_err(error)?
            .query_map(params![thread, command, cutoff], |row| row.get(0))
            .map_err(error)?
            .collect::<Result<HashSet<_>, _>>()
            .map_err(error)?;
        let answer = if stopped.is_empty() {
            format!("No pending {command} requests in this thread.")
        } else {
            format!("Stopping {command} requests in this thread.")
        };
        tx.execute(
            "INSERT INTO jobs (id,submission,keyword,status,answer,session)
             VALUES (?1,?2,?3,'ready',?4,(SELECT session FROM sessions WHERE thread=?5 ORDER BY rowid DESC LIMIT 1))",
            params![submission.jobs[0],submission.id,command,answer,thread],
        ).map_err(error)?;
        tx.commit().map_err(error)?;
        Ok(stopped)
    }
    pub fn start(&self, job: &str) -> Result<bool, String> {
        self.db
            .execute(
                "UPDATE jobs SET status='running' WHERE id=?1 AND status='queued'",
                [job],
            )
            .map(|n| n == 1)
            .map_err(error)
    }
    pub fn fail(&self, job: &str, failure: &HookError) -> Result<(), String> {
        self.db
            .execute(
                "UPDATE jobs SET status='failed',project=NULL,error_code=?1,error_provider=?2 WHERE id=?3 AND status='running'",
                params![failure.code, failure.provider, job],
            )
            .map_err(error)?;
        Ok(())
    }
    fn save_session(db: &Connection, thread: &str, session: &Session) -> rusqlite::Result<()> {
        db.execute(
            "INSERT OR REPLACE INTO sessions (thread,command,workspace,session,context_ts,answered) VALUES (?1,?2,?3,?4,?5,?6)",
            params![thread,session.command_key,session.workspace.to_string_lossy(),session.session_id,session.context_ts,session.answered],
        )?;
        Ok(())
    }
    pub fn checkpoint(&mut self, job: &str, thread: &str, session: &Session) -> Result<(), String> {
        let tx = self.db.transaction().map_err(error)?;
        Self::save_session(&tx, thread, session).map_err(error)?;
        tx.execute(
            "UPDATE jobs SET session=?1 WHERE id=?2",
            params![session.session_id, job],
        )
        .map_err(error)?;
        tx.commit().map_err(error)
    }
    pub fn complete(
        &mut self,
        job: &str,
        thread: &str,
        session: &Session,
        answer: &str,
        author: Option<&str>,
    ) -> Result<(), String> {
        let tx = self.db.transaction().map_err(error)?;
        Self::save_session(&tx, thread, session).map_err(error)?;
        tx.execute(
            "UPDATE jobs SET status='ready',project=NULL,answer=?1,author=?2,session=?3 WHERE id=?4 AND status='running'",
            params![answer, author, session.session_id, job],
        )
        .map_err(error)?;
        tx.commit().map_err(error)
    }
    pub fn claim(&self, job: &str) -> Result<bool, String> {
        self.db
            .execute(
                "UPDATE jobs SET status='sending',answer=NULL,error_code=NULL,error_provider=NULL,claimed_at=unixepoch()
                 WHERE id=?1 AND status IN ('ready','failed')",
                [job],
            )
            .map(|n| n == 1)
            .map_err(error)
    }
    pub fn delivered(&mut self, job: &str, ts: &str) -> Result<bool, String> {
        let tx = self.db.transaction().map_err(error)?;
        tx.execute(
            "INSERT OR IGNORE INTO replies (thread,ts,session,author)
             SELECT s.thread,?2,j.session,j.author FROM jobs j JOIN submissions s ON s.id=j.submission
             WHERE j.id=?1 AND j.status='sending' AND j.session IS NOT NULL",
            params![job, ts],
        ).map_err(error)?;
        let delivered = tx.execute(
            "UPDATE jobs SET status='delivered',session=NULL,author=NULL,claimed_at=NULL WHERE id=?1 AND status='sending'",
            [job],
        ).map_err(error)?;
        tx.commit().map_err(error)?;
        Ok(delivered == 1)
    }
}
fn fingerprint(thread: &str, ts: &str, text: &str) -> [u8; 32] {
    Sha256::new()
        .chain_update(thread)
        .chain_update([0])
        .chain_update(ts)
        .chain_update([0])
        .chain_update(text)
        .finalize()
        .into()
}

pub fn thread_key(event: &Event) -> String {
    serde_json::to_string(&[&event.team, &event.user, &event.channel, &event.thread_ts]).unwrap()
}
pub fn job_id(event: &Event) -> String {
    let key = serde_json::to_vec(&[&event.team, &event.user, &event.channel, &event.ts]).unwrap();
    format!("{:x}", Sha256::digest(key))
}
pub fn paired_job_id(id: &str, keyword: &str) -> String {
    let hash = Sha256::new()
        .chain_update(id)
        .chain_update(":")
        .chain_update(keyword)
        .finalize();
    format!("{hash:x}")
}
