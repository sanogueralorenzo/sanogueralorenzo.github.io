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

impl Feed {
    pub fn open(access: &Access) -> Result<Self> {
        let mut db = Connection::open(access.0.join("conversation.sqlite"))?;
        db.execute_batch(
            "CREATE TABLE IF NOT EXISTS feed(id TEXT PRIMARY KEY, record TEXT NOT NULL)",
        )?;
        import(&mut db, access)?;
        let mut rows = IndexMap::new();
        let mut latest = HashMap::new();
        for result in db
            .prepare("SELECT record FROM feed ORDER BY rowid")?
            .query_map([], |r| r.get::<_, String>(0))?
        {
            let row: Row = serde_json::from_str(&result?)?;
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

    pub fn restore(&mut self) -> HashMap<String, Thread> {
        let mut threads = HashMap::new();
        for (key, id) in &self.latest {
            let row = &mut self.rows[id];
            let codex = key.starts_with("codex");
            let busy = row.state == "working" && codex;
            if row.state == "working" && !codex {
                row.state = "stopped".into();
            }
            threads.insert(
                key.clone(),
                Thread {
                    session: Session {
                        key: key.clone(),
                        cwd: row.cwd.clone(),
                        title: row.text.clone(),
                        busy,
                        updated: row.created,
                        ..Default::default()
                    },
                    goal: row.goal.clone(),
                    disconnected: busy
                        || codex && row.state == "stopped"
                        || row.goal.as_ref().is_some_and(|g| g.status == "active"),
                    turn: Some(Turn {
                        id: row.turn.clone(),
                        local: true,
                        question: row.text.clone(),
                        answer: row.answer.clone(),
                        steers: row.steers.clone(),
                        error: row.error.clone(),
                        stopped: row.state == "stopped",
                        busy,
                        ..Default::default()
                    }),
                    ..Default::default()
                },
            );
        }
        threads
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
        if let Some(previous) = self.latest.insert(key.into(), id) {
            self.rows[&previous].revision = revision;
        }
        Ok(())
    }

    pub fn sync(&mut self, thread: &Thread, revision: u64) {
        let key = &thread.session.key;
        let Some(mut id) = self.latest.get(key).cloned() else {
            return;
        };
        let Some(turn) = &thread.turn else { return };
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
            || !turn.busy;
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
            row.answer.clone_from(&turn.answer);
            self.persist(&id)
        }
    }
}

impl Store {
    pub fn view(&self, row: &Row) -> Value {
        let current = self.feed.latest.get(&row.key) == Some(&row.id);
        let thread = self.threads.get(&row.key).filter(|_| current);
        let turn = thread.and_then(|t| t.turn.as_ref());
        let state = if thread.is_some_and(|t| t.needs_sync()) {
            "reconnecting"
        } else {
            &row.state
        };
        json!({"id":row.id,"text":row.text,"quote":row.quote,"file":row.file,"state":state,
            "answer":turn.map_or(&row.answer,|r|&r.answer),"error":row.error,
            "steers":turn.map_or(&row.steers,|r|&r.steers),"turn":turn.map(|r|&r.id),
            "approval":turn.and_then(|r|r.approvals.front()).map(|a|json!({"id":a.id,"text":a.text})),
            "queue":turn.and_then(|r|r.queue.as_ref()),"recovery":thread.and_then(|t|t.recovery.as_ref()),
            "codex":row.key.starts_with("codex"),"goal":thread.and_then(|t|t.goal.as_ref()),
            "canStop":turn.is_some_and(Turn::can_stop),"parent":row.parent,"created":row.created})
    }
    pub fn history(&self, before: &str) -> Result<Value> {
        let end = self
            .feed
            .rows
            .get_index_of(before)
            .context("Message unavailable.")?;
        let start = end.saturating_sub(40);
        Ok(
            json!({"items":self.feed.rows[start..end].values().map(|r|self.view(r)).collect::<Vec<_>>(),"more":start>0}),
        )
    }
}
