use rusqlite::{Connection, OptionalExtension, params};

pub struct Session {
    pub id: String,
    pub after: u64,
    pub replies: Vec<u64>,
}

pub fn load(db: &Connection, key: &str) -> rusqlite::Result<Option<Session>> {
    db.query_row(
        "SELECT session, after, replies FROM sessions WHERE scope=?1",
        [key],
        |row| {
            Ok(Session {
                id: row.get(0)?,
                after: row.get::<_, i64>(1)?.max(0) as u64,
                replies: serde_json::from_str(&row.get::<_, String>(2)?).unwrap_or_default(),
            })
        },
    )
    .optional()
}

pub fn save(
    db: &Connection,
    key: &str,
    id: &str,
    after: u64,
    replies: &[u64],
) -> rusqlite::Result<()> {
    let after = i64::try_from(after)
        .map_err(|error| rusqlite::Error::ToSqlConversionFailure(Box::new(error)))?;
    db.execute(
        "INSERT OR REPLACE INTO sessions (scope,session,after,replies) VALUES (?1,?2,?3,?4)",
        params![key, id, after, serde_json::json!(replies).to_string()],
    )?;
    Ok(())
}
