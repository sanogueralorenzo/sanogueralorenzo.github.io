use crate::{
    codex::{Model, goals::Goal},
    delivery::Delivery,
    pins::Shortcut,
    turn::ModelSettings,
};
use serde::Serialize;

#[derive(Serialize)]
pub(super) struct Message<'a> {
    pub text: &'a str,
    pub answer: &'a str,
}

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
        enabled: bool,
    },
    Delivery(Delivery),
}
