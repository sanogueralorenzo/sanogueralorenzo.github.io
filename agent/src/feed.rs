mod history;
use crate::{
    Access,
    codex::goals::Goal,
    now,
    server::GO_AHEAD,
    sessions::Store,
    turn::{Image, Session, Thread, Turn},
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
    pub prefix: String,
    #[serde(skip)]
    pub images: Vec<Image>,
    pending: bool,
    quote_len: usize,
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
    fn record(&self) -> Result<String> {
        if self.state == "ready"
            && !self.key.is_empty()
            && !self.turn.is_empty()
            && self.turn != self.id
        {
            return Ok(serde_json::to_string(&json!({
                "id":self.id, "key":self.key, "turn":self.turn,"created":self.created,
                "cwd":self.cwd, "state":self.state,"parent":self.parent,"goal":self.goal,
                "prefix":self.prefix,"file":self.file,"pending":true,
                "quote_len":self.quote_len.max(self.quote.len()),
                "text":if self.text.split_whitespace().next()==Some("/goal") {self.text.as_str()} else {""}
            }))?);
        }
        Ok(serde_json::to_string(self)?)
    }

    fn prompt(&mut self, question: &str) {
        let mut text = question;
        if (!self.pending || self.quote_len > 0)
            && let Some(rest) = text.strip_prefix("Quoted passage:\n")
            && let Some((quote, body)) = rest
                .split_at_checked(self.quote_len)
                .and_then(|(q, t)| t.strip_prefix("\n\n").map(|v| (q, v)))
                .or_else(|| rest.rsplit_once("\n\n"))
        {
            self.quote = quote.into();
            text = body;
        }
        if self.text.is_empty() {
            if !self.file.is_empty() {
                text = text.rsplit_once("\nShared file: ").map_or(text, |(t, _)| t);
                text = text
                    .strip_suffix(&format!("\n\n{}", self.file))
                    .unwrap_or(text);
            }
            self.text = format!("{}{}", self.prefix, text);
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
        if db.query_row("PRAGMA user_version", [], |r| r.get::<_, i32>(0))? == 1 {
            let tx = db.transaction()?;
            tx.execute(
                "UPDATE feed SET record=json_set(record,'$.text',?1)
                 WHERE json_extract(record,'$.key')=''
                 AND json_extract(record,'$.text') GLOB ?2
                 AND substr(json_extract(record,'$.text'),instr(json_extract(record,'$.text'),char(10)||char(10))+2)=?1",
                params![GO_AHEAD, "In reply to this earlier assistant message:\n> *"],
            )?;
            tx.pragma_update(None, "user_version", 2)?;
            tx.commit()?;
        }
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
            params![row.id, row.record()?],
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
            row.prompt(&turn.question);
        }
        if state == "ready" && !turn.images.is_empty() {
            row.images = std::mem::take(&mut turn.images);
        }
        if persist {
            row.turn.clone_from(&turn.id);
            if turn.busy || !turn.steers.is_empty() {
                row.steers.clone_from(&turn.steers);
            }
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

    pub fn resolve(&mut self, row: &Row) -> Result<()> {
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
        Ok(())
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
            "error":row.error, "images":row.images.iter().map(|i|if i.generated {"generated"} else {"upload"}).collect::<Vec<_>>(),
            "steers":row.steers,"turn":turn.map(|r|&r.id),
            "approval":turn.and_then(|r|r.approvals.front()).map(|a|json!({"id":a.id,"text":a.text})),
            "queue":turn.and_then(|r|r.queue.as_ref()),"recovery":thread.and_then(|t|t.recovery.as_ref()),
            "codex":row.key.starts_with("codex"),"goal":thread.and_then(|t|t.goal.as_ref()),
            "canStop":turn.is_some_and(Turn::can_stop),"parent":row.parent,"created":row.created});
        if since == 0 || row.answered > since || row.answer.is_empty() {
            data["answer"] = json!(row.answer);
        }
        data
    }

    fn page(&self, before: &str) -> Result<(Vec<Row>, bool)> {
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
        page.reverse();
        Ok((page, more))
    }
}
