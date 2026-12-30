use crate::{Engine, Session, claude};
use futures_util::future::join_all;
use std::collections::HashMap;

impl Engine {
    pub async fn directory(&self, since: u64, archived: bool) -> (Vec<Session>, bool) {
        let lists = join_all(
            self.config
                .providers
                .iter()
                .map(|(name, config)| async move {
                    if let Some(api) = self.codex.get(name) {
                        api.directory(None, since, archived).await
                    } else {
                        let mut catalog = self.pin_sync.lock().await;
                        claude::directory(name, &config.home, &mut catalog, since, archived).await
                    }
                }),
        )
        .await;
        let incomplete = lists.iter().any(Result::is_err);
        let mut sessions: HashMap<_, _> = lists
            .into_iter()
            .flatten()
            .flatten()
            .map(|s| (s.key.clone(), s))
            .collect();
        if !archived {
            let store = self.store.lock();
            for row in store.history.recent() {
                let session = &store.threads[&row.key].session;
                if (row.created >= since || row.active() || session.unread.is_some())
                    && !sessions.contains_key(&row.key)
                {
                    sessions.insert(row.key.clone(), session.clone());
                }
            }
        }
        (sessions.into_values().collect(), incomplete)
    }
}
