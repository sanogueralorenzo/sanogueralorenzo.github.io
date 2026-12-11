use super::config::{Event, Message};
use crate::agent::errors::HookError;
use rusqlite::{Connection, OptionalExtension, Params, params};
use serde::Serialize;
use serde_json::{Value, json};
use sha2::{Digest, Sha256};
use std::{
    collections::{HashMap, HashSet},
    path::{Path, PathBuf},
    sync::Arc,
};

fn error(_: rusqlite::Error) -> String {
    "Local bridge storage failed".into()
}

pub(super) fn timestamp_key(ts: &str) -> String {
    // Pad validated Slack timestamps so text comparisons preserve microsecond order.
    let (seconds, fraction) = ts.split_once('.').unwrap();
    format!("{seconds:0>15}.{fraction:0<6}")
}

pub struct Request {
    pub event: Event,
    pub thread: String,
    pub project: Option<PathBuf>,
    pub request: String,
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
             CREATE TEMP TABLE submissions (
                 id TEXT PRIMARY KEY, thread TEXT NOT NULL, channel TEXT NOT NULL, ts TEXT NOT NULL,
                 ts_key TEXT NOT NULL, thread_ts TEXT NOT NULL, stop INTEGER NOT NULL, pending INTEGER NOT NULL
             );
             CREATE TEMP TABLE jobs (
                 id TEXT PRIMARY KEY, submission TEXT NOT NULL REFERENCES submissions(id) ON DELETE CASCADE,
                 keyword TEXT NOT NULL, status TEXT NOT NULL, project TEXT, answer TEXT, session TEXT, author TEXT, claimed_at INTEGER
             );
             CREATE INDEX temp.jobs_by_submission ON jobs(submission);
             CREATE TEMP TABLE replies (thread TEXT, ts TEXT, session TEXT, author TEXT, PRIMARY KEY(thread, ts));
             CREATE TEMP TABLE stops (thread TEXT NOT NULL, keyword TEXT NOT NULL, ts TEXT NOT NULL, PRIMARY KEY(thread, keyword));",
        ).map_err(error)?;
        Ok(Self { db })
    }
    fn submissions(&self, condition: &str, args: impl Params) -> Result<Vec<Submission>, String> {
        let mut statement = self.db.prepare(&format!(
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
            .query_row(sql, args, |r| {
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
            .prepare("SELECT session FROM sessions WHERE thread=?1 AND session IS NOT NULL")
            .map_err(error)?;
        statement
            .query_map([thread], |row| row.get(0))
            .map_err(error)?
            .collect::<Result<_, _>>()
            .map_err(error)
    }
    pub fn reply_receipts(
        &self,
        thread: &str,
        messages: &[Message],
    ) -> Result<HashMap<String, ReplyReceipt>, String> {
        let timestamps = json!(
            messages
                .iter()
                .map(|message| &message.ts)
                .collect::<Vec<_>>()
        );
        let mut statement = self
            .db
            .prepare(
                "SELECT ts,session,author FROM replies
                 WHERE thread=?1 AND session IS NOT NULL AND ts IN (SELECT value FROM json_each(?2))",
            )
            .map_err(error)?;
        statement
            .query_map(params![thread, timestamps.to_string()], |r| {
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
    pub fn status(&self, job: &str) -> Result<Option<Value>, String> {
        let row = self
            .db
            .query_row(
                "SELECT status,answer,keyword FROM jobs WHERE id=?1",
                [job],
                |r| {
                    Ok((
                        r.get::<_, String>(0)?,
                        r.get::<_, Option<String>>(1)?,
                        r.get::<_, String>(2)?,
                    ))
                },
            )
            .optional()
            .map_err(error)?;
        Ok(row.map(|(status, answer, keyword)| {
            let mut value = json!({"job":job,"status":status});
            if status == "ready" {
                value["answer"] = json!(answer);
            }
            if status == "failed" {
                value["keyword"] = json!(keyword);
                let stored: Value = answer
                    .and_then(|a| serde_json::from_str(&a).ok())
                    .unwrap_or(Value::Null);
                value["error"] = HookError::from_parts(
                    stored["code"].as_str().unwrap_or(""),
                    stored["provider"].as_str().unwrap_or(""),
                )
                .public();
            }
            value
        }))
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
                 SELECT rowid FROM submissions s WHERE NOT EXISTS (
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
    ) -> Result<String, String> {
        Self::prune(db)?;
        let key = timestamp_key(&submission.event.ts);
        db.execute(
            "INSERT INTO submissions (id,thread,channel,ts,thread_ts,stop,ts_key,pending) VALUES (?1,?2,?3,?4,?5,?6,?7,1)",
            params![submission.id,thread,submission.event.channel,submission.event.ts,submission.event.thread_ts,submission.stop,key],
        ).map_err(error)?;
        Ok(key)
    }

    pub fn admit(
        &mut self,
        thread: &str,
        submission: &mut Submission,
        jobs: Vec<Job>,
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
        if queued.is_empty() {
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
    ) -> Result<Vec<String>, String> {
        let tx = self.db.transaction().map_err(error)?;
        let cutoff = Self::insert_submission(&tx, thread, submission)?;
        tx.execute(
            "INSERT INTO stops (thread,keyword,ts) VALUES (?1,?2,?3)
             ON CONFLICT(thread,keyword) DO UPDATE SET ts=MAX(stops.ts,excluded.ts)",
            params![thread, command, cutoff],
        )
        .map_err(error)?;
        let stopped = tx
            .prepare(
                "UPDATE jobs SET status='cancelled',answer=NULL,author=NULL
                 WHERE keyword=?2 AND status IN ('queued','running','ready','failed')
                 AND submission IN (SELECT id FROM submissions WHERE thread=?1 AND ts_key<?3)
                 RETURNING id",
            )
            .map_err(error)?
            .query_map(params![thread, command, cutoff], |row| row.get(0))
            .map_err(error)?
            .collect::<Result<Vec<_>, _>>()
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
                "UPDATE jobs SET status='failed',answer=?1 WHERE id=?2 AND status='running'",
                params![failure.public().to_string(), job],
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
            "UPDATE jobs SET status='ready',answer=?1,author=?2 WHERE id=?3",
            params![answer, author, job],
        )
        .map_err(error)?;
        tx.commit().map_err(error)
    }
    pub fn claim(&self, job: &str) -> Result<bool, String> {
        self.db
            .execute(
                "UPDATE jobs SET status='sending',answer=NULL,claimed_at=unixepoch() WHERE id=?1 AND status IN ('ready','failed')",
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
            "UPDATE jobs SET status='delivered',author=NULL,claimed_at=NULL WHERE id=?1 AND status='sending'",
            [job],
        ).map_err(error)?;
        tx.commit().map_err(error)?;
        Ok(delivered == 1)
    }
}
pub fn thread_key(event: &Event) -> String {
    json!([event.team, event.user, event.channel, event.thread_ts]).to_string()
}
pub fn job_id(event: &Event) -> String {
    format!(
        "{:x}",
        Sha256::digest(
            json!([event.team, event.user, event.channel, event.ts])
                .to_string()
                .as_bytes()
        )
    )
}
pub fn paired_job_id(id: &str, keyword: &str) -> String {
    format!("{:x}", Sha256::digest(format!("{id}:{keyword}")))
}
