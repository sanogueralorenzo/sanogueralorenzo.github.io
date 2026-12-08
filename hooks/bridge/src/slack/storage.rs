use super::{
    config::{Command, Event, Message, keyword},
    errors::HookError,
};
use rusqlite::{Connection, OptionalExtension, Params, params};
use serde::{Deserialize, Serialize};
use serde_json::{Value, json};
use sha2::{Digest, Sha256};
use std::{
    collections::{HashMap, HashSet},
    fs::File,
    os::{fd::AsRawFd, unix::fs::OpenOptionsExt},
    path::{Path, PathBuf},
};

const SESSIONS: &str = "CREATE TABLE IF NOT EXISTS sessions (
    thread TEXT NOT NULL, command TEXT NOT NULL, workspace TEXT NOT NULL,
    session TEXT, context_ts TEXT, answered INTEGER NOT NULL DEFAULT 0,
    PRIMARY KEY(thread, command, workspace)
);";

fn error(_: rusqlite::Error) -> String {
    "Local bridge storage failed".into()
}

pub(super) fn timestamp_key(ts: &str) -> String {
    // Pad validated Slack timestamps so text comparisons preserve microsecond order.
    let (seconds, fraction) = ts.split_once('.').unwrap();
    format!("{seconds:0>15}.{fraction:0<6}")
}

fn open_db(folder: &Path) -> Result<(Connection, File), String> {
    std::fs::create_dir_all(folder).map_err(|_| "Cannot create private state")?;
    let path = folder.join("sessions.sqlite3");
    let owner = File::options()
        .read(true)
        .write(true)
        .create(true)
        .truncate(false)
        .mode(0o600)
        .open(folder.join("sessions.lock"))
        .map_err(|_| "Cannot open private state")?;
    if unsafe { libc::flock(owner.as_raw_fd(), libc::LOCK_EX | libc::LOCK_NB) } != 0 {
        return Err("Browser Hooks is already running for this data folder".into());
    }
    let mut db = Connection::open(path).map_err(error)?;
    db.execute_batch("PRAGMA secure_delete=ON;")
        .map_err(error)?;
    let tx = db.transaction().map_err(error)?;
    tx.execute_batch(SESSIONS).map_err(error)?;
    let answered_exists: bool = tx
        .query_row(
            "SELECT EXISTS(SELECT 1 FROM pragma_table_info('sessions') WHERE name='answered')",
            [],
            |row| row.get(0),
        )
        .map_err(error)?;
    if !answered_exists {
        tx.execute(
            "ALTER TABLE sessions ADD COLUMN answered INTEGER NOT NULL DEFAULT 1",
            [],
        )
        .map_err(error)?;
    }
    if tx
        .query_row(
            "SELECT pk=0 FROM pragma_table_info('sessions') WHERE name='command'",
            [],
            |row| row.get::<_, bool>(0),
        )
        .map_err(error)?
    {
        tx.execute_batch("ALTER TABLE sessions RENAME TO previous_sessions;")
            .map_err(error)?;
        tx.execute_batch(SESSIONS).map_err(error)?;
        tx.execute_batch(
            "INSERT INTO sessions (thread,command,workspace,session,context_ts,answered)
             SELECT thread,command,workspace,session,context_ts,answered FROM previous_sessions;
             DROP TABLE previous_sessions;",
        )
        .map_err(error)?;
    }
    tx.execute_batch(
        "DROP TABLE IF EXISTS main.reply_groups;
         DROP TABLE IF EXISTS main.stops;
         DROP TABLE IF EXISTS main.replies;
         DROP TABLE IF EXISTS main.jobs;",
    )
    .map_err(error)?;
    tx.commit().map_err(error)?;
    db.execute_batch(
        "ATTACH DATABASE ':memory:' AS queue;
         CREATE TABLE queue.jobs (id TEXT PRIMARY KEY, thread TEXT, status TEXT, answer TEXT, request TEXT, session TEXT, author TEXT, claimed_at INTEGER);
         CREATE TABLE queue.replies (thread TEXT, ts TEXT, session TEXT, author TEXT, PRIMARY KEY(thread, ts));
         CREATE TABLE queue.stops (thread TEXT NOT NULL, keyword TEXT NOT NULL, ts TEXT NOT NULL, PRIMARY KEY(thread, keyword));
         CREATE TABLE queue.reply_groups (id TEXT PRIMARY KEY, thread TEXT NOT NULL, payload TEXT NOT NULL);",
    ).map_err(error)?;
    Ok((db, owner))
}

#[derive(Deserialize, Serialize)]
pub struct Request {
    pub event: Event,
    pub command: Command,
    pub project: Option<PathBuf>,
    pub request: String,
    pub workspace: PathBuf,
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
    pub thread: String,
    pub input: Request,
}
pub struct ReplyReceipt {
    pub session: String,
    pub author: Option<String>,
}
pub struct Storage {
    db: Connection,
    _owner: File,
}
impl Storage {
    pub fn open(folder: &Path) -> Result<Self, String> {
        let (db, owner) = open_db(folder)?;
        Ok(Self { db, _owner: owner })
    }
    fn jobs(db: &Connection, sql: &str, args: impl Params) -> Result<Vec<Job>, String> {
        let mut statement = db.prepare(sql).map_err(error)?;
        let rows = statement
            .query_map(args, |r| {
                Ok((
                    r.get::<_, String>(0)?,
                    r.get::<_, String>(1)?,
                    r.get::<_, String>(2)?,
                ))
            })
            .map_err(error)?;
        rows.map(|row| {
            let (id, thread, input) = row.map_err(error)?;
            let input = serde_json::from_str(&input)
                .map_err(|_| "Local bridge saved request is invalid")?;
            Ok(Job { id, thread, input })
        })
        .collect()
    }
    pub fn pending(&self, thread: &str) -> Result<Vec<Job>, String> {
        Self::jobs(
            &self.db,
            "SELECT id,thread,request FROM jobs WHERE thread=?1 AND status IN ('queued','running')",
            [thread],
        )
    }
    pub fn recover(&self, team: &str, user: &str) -> Result<Vec<Job>, String> {
        Self::jobs(
            &self.db,
            "SELECT id,thread,request FROM jobs WHERE request IS NOT NULL AND status IN ('queued','running','ready','failed','cancelled') AND json_extract(thread,'$[0]')=?1 AND json_extract(thread,'$[1]')=?2 ORDER BY rowid",
            [team, user],
        )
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
                "SELECT status,answer,CASE WHEN status='failed' THEN json_extract(request,'$.event.text') END FROM jobs WHERE id=?1",
                [job],
                |r| Ok((r.get::<_, String>(0)?, r.get::<_, Option<String>>(1)?, r.get::<_, Option<String>>(2)?)),
            )
            .optional()
            .map_err(error)?;
        Ok(row.map(|(status, answer, text)| {
            let mut value = json!({"job":job,"status":status});
            if status == "ready" {
                value["answer"] = json!(answer);
            }
            if status == "failed" {
                value["keyword"] = json!(keyword(text.as_deref().unwrap_or("Command")));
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
    pub fn reply_group(&self, id: &str) -> Result<Option<Value>, String> {
        let payload: Option<String> = self
            .db
            .query_row(
                "SELECT payload FROM reply_groups WHERE id=?1",
                [id],
                |row| row.get(0),
            )
            .optional()
            .map_err(error)?;
        payload
            .map(|payload| {
                serde_json::from_str(&payload)
                    .map_err(|_| "Local bridge saved group is invalid".into())
            })
            .transpose()
    }

    pub fn reply_groups(&self, team: &str, user: &str) -> Result<Vec<Value>, String> {
        let mut statement = self.db.prepare(
            "SELECT payload FROM reply_groups WHERE json_extract(thread,'$[0]')=?1 AND json_extract(thread,'$[1]')=?2 ORDER BY rowid",
        ).map_err(error)?;
        statement
            .query_map([team, user], |row| row.get::<_, String>(0))
            .map_err(error)?
            .map(|row| {
                serde_json::from_str(&row.map_err(error)?)
                    .map_err(|_| "Local bridge saved group is invalid".into())
            })
            .collect()
    }

    pub fn clean_reaction(&mut self, id: &str) -> Result<bool, String> {
        let tx = self.db.transaction().map_err(error)?;
        let group = tx.query_row(
            "DELETE FROM reply_groups WHERE id=?1
             AND NOT EXISTS (SELECT 1 FROM jobs WHERE jobs.id IN (SELECT value FROM json_each(reply_groups.payload,'$.jobs'))
                             AND jobs.status IN ('queued','running','ready','failed'))
             RETURNING payload",
            [id],
            |row| row.get::<_, String>(0),
        ).optional().map_err(error)?;
        let cancelled = tx.execute(
            "UPDATE jobs SET request=NULL WHERE status='cancelled' AND request IS NOT NULL AND (
                id IN (SELECT value FROM json_each(?2,'$.jobs'))
                OR (id=?1 AND NOT EXISTS (SELECT 1 FROM reply_groups WHERE id=?1))
             )",
            params![id, group],
        ).map_err(error)?;
        tx.commit().map_err(error)?;
        Ok(group.is_some() || cancelled > 0)
    }

    fn prune(db: &Connection) -> Result<(), String> {
        db.execute_batch(
            "DELETE FROM reply_groups WHERE rowid IN (
                 SELECT rowid FROM reply_groups g WHERE NOT EXISTS (
                     SELECT 1 FROM jobs j WHERE j.id IN (SELECT value FROM json_each(g.payload,'$.jobs'))
                     AND (j.status IN ('queued','running','ready','failed') OR j.claimed_at > unixepoch()-60)
                 ) ORDER BY rowid DESC LIMIT -1 OFFSET 512
             );
             DELETE FROM jobs WHERE rowid IN (
                 SELECT rowid FROM jobs j
                 WHERE (j.status IN ('delivered','cancelled') OR (j.status='sending' AND j.claimed_at <= unixepoch()-60))
                 AND j.id NOT IN (SELECT member.value FROM reply_groups g, json_each(g.payload,'$.jobs') member)
                 ORDER BY rowid DESC LIMIT -1 OFFSET 512
             );
             DELETE FROM replies WHERE rowid IN (SELECT rowid FROM replies ORDER BY rowid DESC LIMIT -1 OFFSET 512);
             DELETE FROM stops WHERE rowid IN (SELECT rowid FROM stops ORDER BY ts DESC LIMIT -1 OFFSET 512);",
        ).map_err(error)
    }

    pub fn admit(&mut self, jobs: &[Job], group: Option<&Value>) -> Result<Vec<bool>, String> {
        let tx = self.db.transaction().map_err(error)?;
        Self::prune(&tx)?;
        let mut count: i64 = tx.query_row(
            "SELECT count(*) FROM jobs WHERE status IN ('queued','running','ready','failed') AND request IS NOT NULL",
            [], |row| row.get(0),
        ).map_err(error)?;
        let mut queued = Vec::with_capacity(jobs.len());
        for job in jobs {
            let cancelled: bool = tx
                .query_row(
                    "SELECT EXISTS(SELECT 1 FROM stops WHERE thread=?1 AND keyword=?2 AND ts>?3)",
                    params![
                        job.thread,
                        keyword(&job.input.event.text),
                        timestamp_key(&job.input.event.ts)
                    ],
                    |row| row.get(0),
                )
                .map_err(error)?;
            if cancelled {
                tx.execute(
                    "INSERT INTO jobs (id,thread,status) VALUES (?1,?2,'cancelled')",
                    params![job.id, job.thread],
                )
                .map_err(error)?;
            } else {
                if count >= 100 {
                    return Err("Command queue is full".into());
                }
                tx.execute(
                    "INSERT INTO jobs (id,thread,status,request) VALUES (?1,?2,'queued',?3)",
                    params![
                        job.id,
                        job.thread,
                        serde_json::to_string(&job.input).unwrap()
                    ],
                )
                .map_err(error)?;
                count += 1;
            }
            queued.push(!cancelled);
        }
        if let Some(group) = group {
            tx.execute(
                "INSERT INTO reply_groups (id,thread,payload) VALUES (?1,?2,?3)",
                params![jobs[0].id, jobs[0].thread, group.to_string()],
            )
            .map_err(error)?;
        }
        tx.commit().map_err(error)?;
        Ok(queued)
    }
    pub fn stop(
        &mut self,
        job: &str,
        thread: &str,
        input: &Request,
    ) -> Result<Vec<String>, String> {
        let command = keyword(&input.event.text);
        let cutoff = timestamp_key(&input.event.ts);
        let tx = self.db.transaction().map_err(error)?;
        Self::prune(&tx)?;
        tx.execute(
            "INSERT INTO stops (thread,keyword,ts) VALUES (?1,?2,?3)
             ON CONFLICT(thread,keyword) DO UPDATE SET ts=MAX(stops.ts,excluded.ts)",
            params![thread, command, cutoff],
        )
        .map_err(error)?;
        let stopped: Vec<_> = Self::jobs(
            &tx,
            "SELECT id,thread,request FROM jobs WHERE thread=?1 AND request IS NOT NULL AND status IN ('queued','running','ready','failed')",
            [thread],
        )?
        .into_iter()
        .filter(|job| {
            keyword(&job.input.event.text) == command && timestamp_key(&job.input.event.ts) < cutoff
        })
        .map(|job| job.id)
        .collect();
        for id in &stopped {
            tx.execute(
                "UPDATE jobs SET status='cancelled',answer=NULL,request=json_set(request,'$.event.messages',json('[]'),'$.event.text','','$.request',''),author=NULL WHERE id=?1",
                [id],
            )
            .map_err(error)?;
        }
        let answer = if stopped.is_empty() {
            format!("No pending {command} requests in this thread.")
        } else {
            format!("Stopping {command} requests in this thread.")
        };
        tx.execute(
            "INSERT INTO jobs (id,thread,status,answer,request,session) VALUES (?1,?2,'ready',?3,?4,(SELECT session FROM sessions WHERE thread=?2 ORDER BY rowid DESC LIMIT 1))",
            params![job,thread,answer,serde_json::to_string(input).unwrap()],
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
                "UPDATE jobs SET status='sending',answer=NULL,request=NULL,claimed_at=unixepoch() WHERE id=?1 AND status IN ('ready','failed')",
                [job],
            )
            .map(|n| n == 1)
            .map_err(error)
    }
    pub fn delivered(&mut self, job: &str, ts: &str) -> Result<bool, String> {
        let tx = self.db.transaction().map_err(error)?;
        let delivered: Option<(String, Option<String>, Option<String>)> = tx
            .query_row(
                "SELECT thread,session,author FROM jobs WHERE id=?1 AND status='sending'",
                [job],
                |r| Ok((r.get(0)?, r.get(1)?, r.get(2)?)),
            )
            .optional()
            .map_err(error)?;
        if let Some((thread, session, author)) = &delivered {
            if let Some(session) = session {
                tx.execute(
                    "INSERT OR IGNORE INTO replies (thread,ts,session,author) VALUES (?1,?2,?3,?4)",
                    params![thread, ts, session, author],
                )
                .map_err(error)?;
            }
            tx.execute(
                "UPDATE jobs SET status='delivered',author=NULL,claimed_at=NULL WHERE id=?1",
                [job],
            )
            .map_err(error)?;
        }
        tx.commit().map_err(error)?;
        Ok(delivered.is_some())
    }
}
pub fn thread_key(event: &Event) -> String {
    storage_json(&json!([
        event.team,
        event.user,
        event.channel,
        event.thread_ts
    ]))
}
pub fn job_id(event: &Event) -> String {
    format!(
        "{:x}",
        Sha256::digest(
            storage_json(&json!([event.team, event.user, event.channel, event.ts])).as_bytes()
        )
    )
}
pub fn paired_job_id(id: &str, keyword: &str) -> String {
    format!("{:x}", Sha256::digest(format!("{id}:{keyword}")))
}

pub fn storage_json(value: &Value) -> String {
    match value {
        Value::String(s) => {
            let escaped = serde_json::to_string(s).unwrap();
            escaped
                .chars()
                .map(|c| {
                    if c as u32 >= 127 {
                        c.encode_utf16(&mut [0; 2])
                            .iter()
                            .map(|u| format!("\\u{u:04x}"))
                            .collect::<String>()
                    } else {
                        c.to_string()
                    }
                })
                .collect()
        }
        Value::Array(items) => format!(
            "[{}]",
            items
                .iter()
                .map(storage_json)
                .collect::<Vec<_>>()
                .join(", ")
        ),
        Value::Object(items) => {
            let mut keys: Vec<_> = items.keys().collect();
            keys.sort();
            format!(
                "{{{}}}",
                keys.into_iter()
                    .map(|k| format!(
                        "{}: {}",
                        storage_json(&Value::String(k.clone())),
                        storage_json(&items[k])
                    ))
                    .collect::<Vec<_>>()
                    .join(", ")
            )
        }
        _ => value.to_string(),
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use serde_json::json;

    #[test]
    fn storage_identifiers_keep_the_persisted_json_format() {
        assert_eq!(
            storage_json(&json!(["ETEST", "🧪", "\u{7f}"])),
            r#"["ETEST", "\ud83e\uddea", "\u007f"]"#
        );
        assert_eq!(
            storage_json(&json!({"start":["cli"],"resume":["cli","{session_id}"]})),
            r#"{"resume": ["cli", "{session_id}"], "start": ["cli"]}"#
        );
    }
}
