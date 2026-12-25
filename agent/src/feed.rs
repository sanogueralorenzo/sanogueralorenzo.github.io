use crate::{
    Access,
    codex::goals::Goal,
    now,
    sessions::Store,
    turn::{Session, Thread, Turn},
};
use anyhow::{Context, Result};
use indexmap::IndexMap;
use rusqlite::{Connection, OpenFlags, params};
use serde::{Deserialize, Serialize};
use serde_json::{Value, json};
use std::collections::HashMap;
use uuid::Uuid;

pub const PAGE: usize = 10;

#[derive(Default, Clone, Serialize, Deserialize)]
#[serde(default)]
pub struct Row {
    pub id: String,
    pub text: String,
    pub quote: String,
    pub file: String,
    pub state: String,
    pub key: String,
    pub cwd: String,
    pub turn: String,
    pub answer: String,
    pub error: String,
    pub steers: Vec<String>,
    pub goal: Option<Goal>,
    pub parent: String,
    pub created: u64,
    #[serde(skip)]
    pub revision: u64,
    #[serde(skip)]
    pub seq: i64,
    #[serde(skip)]
    answered: u64,
    #[serde(skip)]
    queued: bool,
}

impl Row {
    pub fn new(id: String, text: String) -> Self {
        Self {
            id,
            text,
            created: now(),
            ..Self::default()
        }
    }
    fn thread(&self) -> Thread {
        let codex = self.key.starts_with("codex");
        let busy = self.active();
        Thread {
            session: Session {
                key: self.key.clone(),
                cwd: self.cwd.clone(),
                title: self.text.clone(),
                busy,
                updated: self.created,
                ..Default::default()
            },
            goal: self.goal.clone(),
            disconnected: busy
                || codex && self.state == "stopped"
                || self.goal.as_ref().is_some_and(|g| g.status == "active"),
            turn: Some(Turn {
                id: self.turn.clone(),
                local: true,
                question: self.text.clone(),
                steers: self.steers.clone(),
                error: self.error.clone(),
                stopped: self.state == "stopped",
                busy,
                ..Default::default()
            }),
            ..Default::default()
        }
    }

    pub fn active(&self) -> bool {
        self.state == "working"
    }
}

pub struct Feed {
    db: Connection,
    pub rows: IndexMap<String, Row>,
    pub latest: HashMap<String, String>,
    pub failure: Option<String>,
}

fn import(db: &mut Connection, access: &Access) -> Result<()> {
    let path = access.0.join("durable.sqlite");
    if !path.exists() || db.query_row("PRAGMA user_version", [], |r| r.get::<_, i32>(0))? > 0 {
        return Ok(());
    }
    let old = Connection::open_with_flags(path, OpenFlags::SQLITE_OPEN_READ_ONLY)?;
    let mut select = old.prepare(
        "SELECT s.request_id,
                json_extract(q.record,'$.model[0].content'),
                json_extract(q.record,'$.model[0].timestamp'),
                json_extract(a.record,'$.model[0].content')
        FROM submissions s JOIN entries q ON q.id=json_extract(s.record,'$.entry')
        JOIN entries a ON a.id=json_extract(s.record,'$.answer')
        WHERE json_extract(a.record,'$.kind')='agent.result' ORDER BY s.id",
    )?;
    let mut records = select.query([])?;
    let tx = db.transaction()?;
    while let Some(r) = records.next()? {
        let id: String = r.get(0)?;
        let mut row = Row::new(id, r.get(1)?);
        row.created = r.get::<_, i64>(2)?.try_into()?;
        let blocks: Value = serde_json::from_str(&r.get::<_, String>(3)?)?;
        row.answer = blocks
            .as_array()
            .into_iter()
            .flatten()
            .filter_map(|v| v["text"].as_str())
            .collect::<Vec<_>>()
            .join("\n");
        row.state = "ready".into();
        tx.execute(
            "INSERT OR IGNORE INTO feed VALUES(?1,?2)",
            params![row.id, serde_json::to_string(&row)?],
        )?;
    }
    tx.pragma_update(None, "user_version", 1)?;
    tx.commit()?;
    Ok(())
}

fn decode(r: &rusqlite::Row) -> rusqlite::Result<Row> {
    let mut row: Row = serde_json::from_str(r.get_ref(1)?.as_str()?).map_err(|e| {
        rusqlite::Error::FromSqlConversionFailure(1, rusqlite::types::Type::Text, Box::new(e))
    })?;
    row.seq = r.get(0)?;
    if row.active() {
        row.answer.clear();
        if !row.key.starts_with("codex") {
            row.state = "stopped".into();
        }
    }
    Ok(row)
}

impl Feed {
    pub fn open(access: &Access) -> Result<Self> {
        let mut db = Connection::open(access.0.join("conversation.sqlite"))?;
        db.execute_batch(
            "CREATE TABLE IF NOT EXISTS feed(id TEXT PRIMARY KEY, record TEXT NOT NULL)",
        )?;
        import(&mut db, access)?;
        db.execute_batch(
            "CREATE INDEX IF NOT EXISTS feed_thread ON feed(json_extract(record,'$.key'));
             CREATE INDEX IF NOT EXISTS feed_pending ON feed(id)
             WHERE json_extract(record,'$.state') IN ('working','stopped')
                OR json_extract(record,'$.goal') IS NOT NULL",
        )?;
        let mut rows = IndexMap::new();
        let mut latest = HashMap::new();
        let sql = "SELECT rowid,record FROM feed WHERE rowid IN (
            SELECT rowid FROM (SELECT rowid FROM feed ORDER BY rowid DESC LIMIT ?1)
            UNION ALL
            SELECT f.rowid FROM feed f
            WHERE (json_extract(f.record,'$.state') IN ('working','stopped')
                OR json_extract(f.record,'$.goal') IS NOT NULL)
            AND f.rowid = (SELECT max(rowid) FROM feed
                WHERE json_extract(record,'$.key')=json_extract(f.record,'$.key'))
        ) ORDER BY rowid";
        for result in db.prepare(sql)?.query_map([PAGE as i64 + 1], decode)? {
            let row = result?;
            if !row.key.is_empty() {
                latest.insert(row.key.clone(), row.id.clone());
            }
            rows.insert(row.id.clone(), row);
        }
        Ok(Self {
            db,
            rows,
            latest,
            failure: None,
        })
    }

    pub fn restore(&self) -> HashMap<String, Thread> {
        self.latest
            .iter()
            .map(|(key, id)| (key.clone(), self.rows[id].thread()))
            .collect()
    }

    pub fn contains(&self, id: &str) -> Result<bool> {
        Ok(self
            .db
            .query_row("SELECT EXISTS(SELECT 1 FROM feed WHERE id=?1)", [id], |r| {
                r.get(0)
            })?)
    }

    pub fn save(&self, id: &str) -> Result<()> {
        let row = &self.rows[id];
        self.db.execute(
            "INSERT INTO feed VALUES(?1,?2) ON CONFLICT(id) DO UPDATE SET record=excluded.record",
            params![row.id, serde_json::to_string(row)?],
        )?;
        Ok(())
    }
    pub fn persist(&mut self, id: &str) {
        if let Err(e) = self.save(id) {
            self.failure = Some(format!("Could not save progress: {e}"));
        }
    }
    pub fn track(&mut self, mut row: Row, key: &str, cwd: &str, revision: u64) -> Result<()> {
        row.key = key.into();
        row.cwd = cwd.into();
        row.state = "working".into();
        let id = row.id.clone();
        self.rows.insert(id.clone(), row);
        if let Err(e) = self.save(&id) {
            self.rows.shift_remove(&id);
            return Err(e);
        }
        self.rows[&id].seq = self.db.last_insert_rowid();
        if let Some(previous) = self.latest.insert(key.into(), id) {
            let old = &mut self.rows[&previous];
            if old.goal.is_some() || old.state == "stopped" || old.active() || old.queued {
                old.revision = revision;
            }
        }
        Ok(())
    }

    pub fn sync(&mut self, thread: &mut Thread, revision: u64) {
        let key = &thread.session.key;
        let Some(mut id) = self.latest.get(key).cloned() else {
            return;
        };
        let Some(turn) = &mut thread.turn else { return };
        let prev = &self.rows[&id];
        if turn.busy && !prev.active() && turn.id != prev.turn {
            id = Uuid::new_v4().to_string();
            if let Err(e) = self.track(
                Row::new(id.clone(), turn.question.clone()),
                key,
                &thread.session.cwd,
                revision,
            ) {
                self.failure = Some(e.to_string());
                return;
            }
        }
        let row = &mut self.rows[&id];
        let state = if turn.busy {
            "working"
        } else if turn.stopped {
            "stopped"
        } else if !turn.error.is_empty() {
            "failed"
        } else {
            "ready"
        };
        let changed = row.state != state;
        let persist = changed
            || row.turn != turn.id
            || row.goal != thread.goal
            || row.steers != turn.steers
            || row.text.is_empty() && !turn.question.is_empty()
            || !turn.busy && !turn.answer.is_empty();
        row.queued = turn.queue.as_ref().is_some_and(|q| !q.is_empty());
        row.revision = revision;
        row.state = state.into();
        if row.text.is_empty() {
            row.text = turn
                .question
                .split("\nShared file: ")
                .next()
                .unwrap_or_default()
                .to_owned();
            if let Some((quote, text)) = row
                .text
                .strip_prefix("Quoted passage:\n")
                .and_then(|q| q.rsplit_once("\n\n"))
            {
                row.quote = quote.into();
                row.text = text.into();
            }
        }
        if persist {
            row.turn.clone_from(&turn.id);
            row.steers.clone_from(&turn.steers);
            row.error.clone_from(&turn.error);
            row.goal.clone_from(&thread.goal);
            if state == "ready" && !turn.answer.is_empty() {
                row.answer = std::mem::take(&mut turn.answer);
                row.answered = revision;
            }
            self.persist(&id)
        }
    }
}

impl Store {
    pub fn message(&self, id: &str) -> Result<Row> {
        if let Some(row) = self.feed.rows.get(id) {
            return Ok(row.clone());
        }
        self.feed
            .db
            .query_row("SELECT rowid,record FROM feed WHERE id=?1", [id], decode)
            .context("Original message unavailable.")
    }

    pub fn resolve(&mut self, id: &str) -> Result<Row> {
        let row = self.message(id)?;
        if !row.key.is_empty() && !self.feed.latest.contains_key(&row.key) {
            let last = self.feed.db.query_row(
                "SELECT rowid, record FROM feed
                 WHERE json_extract(record,'$.key')=?1 ORDER BY rowid DESC LIMIT 1",
                [&row.key],
                decode,
            )?;
            self.threads.insert(row.key.clone(), last.thread());
            self.feed.latest.insert(row.key.clone(), last.id.clone());
            let index = self.feed.rows.partition_point(|_, r| r.seq < last.seq);
            self.feed.rows.shift_insert(index, last.id.clone(), last);
        }
        Ok(row)
    }

    pub fn prune(&mut self) {
        let feed = &mut self.feed;
        let Some(cutoff) = feed.rows.values().rev().nth(PAGE).map(|r| r.seq) else {
            return;
        };
        feed.rows.retain(|id, row| {
            if row.seq >= cutoff || row.revision + PAGE as u64 > self.version {
                return true;
            }
            if feed.latest.get(&row.key) == Some(id) {
                if row.goal.is_some()
                    || row.state == "stopped"
                    || self
                        .threads
                        .get(&row.key)
                        .is_some_and(|t| t.watching() || t.recovery.is_some())
                {
                    return true;
                }
                feed.latest.remove(&row.key);
                self.threads.remove(&row.key);
            }
            false
        });
    }

    pub fn view(&self, row: &Row, since: u64) -> Value {
        let current = self.feed.latest.get(&row.key) == Some(&row.id);
        let thread = self.threads.get(&row.key).filter(|_| current);
        let turn = thread.and_then(|t| t.turn.as_ref());
        let state = if thread.is_some_and(|t| t.needs_sync()) {
            "reconnecting"
        } else {
            &row.state
        };
        let mut data = json!({"id":row.id,"seq":row.seq,"text":row.text,"quote":row.quote,"file":row.file,"state":state,
            "error":row.error,
            "steers":turn.map_or(&row.steers,|r|&r.steers),"turn":turn.map(|r|&r.id),
            "approval":turn.and_then(|r|r.approvals.front()).map(|a|json!({"id":a.id,"text":a.text})),
            "queue":turn.and_then(|r|r.queue.as_ref()),"recovery":thread.and_then(|t|t.recovery.as_ref()),
            "codex":row.key.starts_with("codex"),"goal":thread.and_then(|t|t.goal.as_ref()),
            "canStop":turn.is_some_and(Turn::can_stop),"parent":row.parent,"created":row.created});
        if since == 0 || row.answered > since || row.answer.is_empty() {
            data["answer"] = json!(row.answer);
        }
        data
    }

    pub fn history(&self, before: &str) -> Result<Value> {
        let db = &self.feed.db;
        let end: i64 = db
            .query_row("SELECT rowid FROM feed WHERE id=?1", [before], |r| r.get(0))
            .context("Message unavailable.")?;
        let mut query = db
            .prepare("SELECT rowid,record FROM feed WHERE rowid<?1 ORDER BY rowid DESC LIMIT ?2")?;
        let mut page = query
            .query_map(params![end, PAGE as i64 + 1], decode)?
            .collect::<rusqlite::Result<Vec<_>>>()?;
        let more = page.len() > PAGE;
        page.truncate(PAGE);
        let items = page
            .iter()
            .rev()
            .map(|r| self.view(self.feed.rows.get(&r.id).unwrap_or(r), 0))
            .collect::<Vec<_>>();
        Ok(json!({"items":items,"more":more}))
    }
}
