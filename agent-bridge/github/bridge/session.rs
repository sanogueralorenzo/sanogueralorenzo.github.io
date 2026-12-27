use rusqlite::{Connection, OptionalExtension, params};
use std::{collections::HashSet, path::Path};

pub struct Session {
    pub id: Option<String>,
    pub last_thread: Option<u64>,
    pub seen: HashSet<u64>,
}

pub fn open(path: &Path) -> Result<Connection, String> {
    let db = Connection::open(path).map_err(|_| "Cannot open GitHub sessions")?;
    db.execute_batch(
        "CREATE TABLE IF NOT EXISTS pr_sessions (
            scope TEXT PRIMARY KEY, session TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS pr_comments (
            scope TEXT NOT NULL, thread INTEGER NOT NULL, comment INTEGER NOT NULL,
            handled INTEGER NOT NULL, PRIMARY KEY (scope, thread, comment)
        );
        CREATE INDEX IF NOT EXISTS latest_handled ON pr_comments(scope) WHERE handled=1;",
    )
    .map_err(|_| "Cannot initialize GitHub sessions")?;
    Ok(db)
}

pub fn load(db: &Connection, scope: &str, thread: u64) -> rusqlite::Result<Session> {
    let id = db
        .query_row(
            "SELECT session FROM pr_sessions WHERE scope=?1",
            [scope],
            |row| row.get(0),
        )
        .optional()?;
    let last_thread = db.query_row(
        "SELECT thread FROM pr_comments WHERE scope=?1 AND handled=1 ORDER BY rowid DESC LIMIT 1",
        [scope],
        |row| row.get::<_, i64>(0),
    ).optional()?.map(|id| id as u64);
    let seen = db
        .prepare("SELECT comment FROM pr_comments WHERE scope=?1 AND thread=?2 AND comment>0 AND handled<>-1")?
        .query_map(params![scope, sql_id(thread)?], |row| {
            Ok(row.get::<_, i64>(0)? as u64)
        })?
        .collect::<rusqlite::Result<_>>()?;
    Ok(Session {
        id,
        last_thread,
        seen,
    })
}

pub fn handled(db: &Connection, scope: &str, thread: u64, comment: i64) -> rusqlite::Result<bool> {
    db.query_row(
        "SELECT EXISTS(SELECT 1 FROM pr_comments WHERE scope=?1 AND thread=?2 AND comment=?3 AND handled<>0)",
        params![scope, sql_id(thread)?, comment],
        |row| row.get(0),
    )
}

pub fn checkpoint(db: &Connection, scope: &str, id: &str) -> rusqlite::Result<()> {
    db.execute(
        "INSERT INTO pr_sessions (scope, session) VALUES (?1, ?2)
        ON CONFLICT(scope) DO UPDATE SET session=excluded.session WHERE session<>excluded.session",
        params![scope, id],
    )?;
    Ok(())
}

pub fn record(
    db: &mut Connection,
    scope: &str,
    thread: u64,
    comment: i64,
    context: &[u64],
    session: Option<&str>,
) -> rusqlite::Result<()> {
    let tx = db.transaction()?;
    if let Some(session) = session {
        checkpoint(&tx, scope, session)?;
        for &id in context {
            remember(&tx, scope, thread, id)?;
        }
    }
    tx.execute(
        "INSERT OR REPLACE INTO pr_comments (scope, thread, comment, handled) VALUES (?1, ?2, ?3, ?4)",
        params![scope, sql_id(thread)?, comment, if session.is_some(){1}else{-1}],
    )?;
    tx.commit()
}

pub fn remember(db: &Connection, scope: &str, thread: u64, comment: u64) -> rusqlite::Result<()> {
    db.prepare_cached(
        "INSERT INTO pr_comments (scope, thread, comment, handled) VALUES (?1, ?2, ?3, 0)
         ON CONFLICT(scope,thread,comment) DO UPDATE SET handled=2 WHERE handled=-1",
    )?
    .execute(params![scope, sql_id(thread)?, sql_id(comment)?])?;
    Ok(())
}

fn sql_id(id: u64) -> rusqlite::Result<i64> {
    i64::try_from(id).map_err(|error| rusqlite::Error::ToSqlConversionFailure(Box::new(error)))
}
