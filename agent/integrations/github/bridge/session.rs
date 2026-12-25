use rusqlite::{Connection, OptionalExtension, params};
use std::collections::HashMap;
use std::path::Path;

pub struct Session {
    pub id: String,
    pub last_thread: Option<u64>,
}

pub fn open(path: &Path) -> Result<Connection, String> {
    let db = Connection::open(path).map_err(|_| "Cannot open GitHub sessions")?;
    db.execute_batch(
        "CREATE TABLE IF NOT EXISTS pr_sessions (
            scope TEXT PRIMARY KEY, session TEXT NOT NULL, last_thread INTEGER
        );
        CREATE TABLE IF NOT EXISTS pr_comments (
            scope TEXT NOT NULL, thread INTEGER NOT NULL, comment INTEGER NOT NULL,
            handled INTEGER NOT NULL DEFAULT 0, PRIMARY KEY (scope, thread, comment)
        );",
    )
    .map_err(|_| "Cannot initialize GitHub sessions")?;
    Ok(db)
}

pub fn load(db: &Connection, scope: &str) -> rusqlite::Result<Option<Session>> {
    db.query_row(
        "SELECT session, last_thread FROM pr_sessions WHERE scope=?1",
        [scope],
        |row| {
            Ok(Session {
                id: row.get(0)?,
                last_thread: row.get::<_, Option<i64>>(1)?.map(|thread| thread as u64),
            })
        },
    )
    .optional()
}

pub fn comments(db: &Connection, scope: &str, thread: u64) -> rusqlite::Result<HashMap<u64, bool>> {
    db.prepare(
        "SELECT comment, handled FROM pr_comments WHERE scope=?1 AND thread=?2 AND comment>0",
    )?
    .query_map(params![scope, sql_id(thread)?], |row| {
        Ok((row.get::<_, i64>(0)? as u64, row.get(1)?))
    })?
    .collect()
}

pub fn handled(db: &Connection, scope: &str, thread: u64, comment: i64) -> rusqlite::Result<bool> {
    db.query_row(
        "SELECT EXISTS(SELECT 1 FROM pr_comments WHERE scope=?1 AND thread=?2 AND comment=?3 AND handled=1)",
        params![scope, sql_id(thread)?, comment],
        |row| row.get(0),
    )
}

pub fn checkpoint(db: &Connection, scope: &str, id: &str) -> rusqlite::Result<()> {
    db.execute(
        "INSERT INTO pr_sessions (scope, session) VALUES (?1, ?2)
        ON CONFLICT(scope) DO UPDATE SET session=excluded.session",
        params![scope, id],
    )?;
    Ok(())
}

pub fn complete(
    db: &mut Connection,
    scope: &str,
    id: &str,
    thread: u64,
    request: i64,
    context: impl IntoIterator<Item = u64>,
) -> rusqlite::Result<()> {
    let tx = db.transaction()?;
    tx.execute(
        "INSERT INTO pr_sessions (scope, session, last_thread) VALUES (?1, ?2, ?3)
        ON CONFLICT(scope) DO UPDATE SET session=excluded.session, last_thread=excluded.last_thread",
        params![scope, id, sql_id(thread)?],
    )?;
    tx.execute(
        "INSERT INTO pr_comments (scope, thread, comment, handled) VALUES (?1, ?2, ?3, 1)
        ON CONFLICT(scope, thread, comment) DO UPDATE SET handled=1",
        params![scope, sql_id(thread)?, request],
    )?;
    for comment in context {
        remember(&tx, scope, thread, comment)?;
    }
    tx.commit()
}

pub fn remember(db: &Connection, scope: &str, thread: u64, comment: u64) -> rusqlite::Result<()> {
    db.execute(
        "INSERT OR IGNORE INTO pr_comments (scope, thread, comment) VALUES (?1, ?2, ?3)",
        params![scope, sql_id(thread)?, sql_id(comment)?],
    )?;
    Ok(())
}

fn sql_id(id: u64) -> rusqlite::Result<i64> {
    i64::try_from(id).map_err(|error| rusqlite::Error::ToSqlConversionFailure(Box::new(error)))
}
