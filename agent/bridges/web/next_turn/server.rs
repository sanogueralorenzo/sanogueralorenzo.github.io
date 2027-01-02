use super::Host;
pub(super) use agent_next_turn::NextTurn;
use axum::{
    Json,
    response::{IntoResponse, Response},
};

pub(super) async fn suggestion(host: &Host, id: &str) -> Response {
    let selected = host.engine.read(|store| {
        store
            .exchange(id)
            .is_some_and(|row| store.subscribed(&row.key))
    });
    let text = if selected {
        host.next_turn
            .suggest(&host.engine, id)
            .await
            .ok()
            .flatten()
    } else {
        None
    };
    Json(text.unwrap_or_default()).into_response()
}
