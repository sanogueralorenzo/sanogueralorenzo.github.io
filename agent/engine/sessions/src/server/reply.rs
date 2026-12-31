use super::feed::Shortcut;
use agent_engine::{CommandError, Delivery, Goal, Model, ModelSettings};
use serde::Serialize;

#[derive(Serialize)]
#[serde(untagged)]
pub enum Reply {
    Empty {},
    Token {
        token: String,
    },
    Error {
        error: String,
    },
    Text {
        text: String,
    },

    Image {
        url: String,
    },
    File {
        url: String,
        name: String,
        local: bool,
        mac: bool,
        size: u64,
    },
    Selected {
        session: String,
        title: String,
    },
    Pins {
        pins: Vec<Shortcut>,
    },
    Goal {
        goal: Option<Goal>,
    },
    Settings(ModelSettings),
    Models {
        models: Vec<Model>,
        model: Option<String>,
        effort: Option<String>,
    },
    Notifications {
        #[serde(rename = "publicKey")]
        public_key: String,
    },
    Delivery(Delivery),
}

impl Reply {
    pub(super) fn error(error: &anyhow::Error) -> Self {
        let hint = match error.downcast_ref::<CommandError>() {
            Some(CommandError::TurnChanged) => " Review your draft before sending.",
            Some(CommandError::Starting) => " Your draft is saved.",
            Some(CommandError::Unconfirmed) => " Your draft is still here.",
            Some(CommandError::ModelUnavailable) => " Reopen the model menu.",
            _ => "",
        };
        Self::Error {
            error: format!("{error}{hint}").chars().take(350).collect(),
        }
    }
}
