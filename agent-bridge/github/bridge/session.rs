use rusqlite::{Connection, OptionalExtension, params};
use std::path::Path;

pub fn open(path: &Path) -> Result<Connection, String> {
    let db = Connection::open(path).map_err(|_| "Cannot open GitHub sessions")?;
    db.execute_batch(
        "CREATE TABLE IF NOT EXISTS pr_sessions (
            scope TEXT PRIMARY KEY, session TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS pr_comments (
            scope TEXT NOT NULL, thread INTEGER NOT NULL, comment INTEGER NOT NULL,
            handled INTEGER NOT NULL, PRIMARY KEY (scope, thread, comment)
        );",
    )
    .map_err(|_| "Cannot initialize GitHub sessions")?;
    Ok(db)
}

pub fn load(db: &Connection, scope: &str) -> rusqlite::Result<Option<String>> {
    db.query_row(
        "SELECT session FROM pr_sessions WHERE scope=?1",
        [scope],
        |row| row.get(0),
    )
    .optional()
}

pub fn handled(db: &Connection, scope: &str, thread: u64, comment: u64) -> rusqlite::Result<bool> {
    db.query_row(
        "SELECT EXISTS(SELECT 1 FROM pr_comments WHERE scope=?1 AND thread=?2 AND comment=?3 AND handled=1)",
        params![scope, sql_id(thread)?, sql_id(comment)?],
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

pub fn complete(db: &Connection, scope: &str, thread: u64, comment: u64) -> rusqlite::Result<()> {
    db.execute(
        "INSERT OR REPLACE INTO pr_comments (scope, thread, comment, handled) VALUES (?1, ?2, ?3, 1)",
        params![scope, sql_id(thread)?, sql_id(comment)?],
    )?;
    Ok(())
}

fn sql_id(id: u64) -> rusqlite::Result<i64> {
    i64::try_from(id).map_err(|error| rusqlite::Error::ToSqlConversionFailure(Box::new(error)))
}
