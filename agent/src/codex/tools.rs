use super::history::Body;
use crate::turn::progress::{Tool, Update, humanize};
use serde::Deserialize;

#[derive(Deserialize)]
#[serde(tag = "type", rename_all = "camelCase")]
pub(super) enum Action {
    Read {
        name: String,
    },
    Search,
    ListFiles,
    #[serde(other)]
    Other,
}

#[derive(Deserialize)]
pub(super) struct Change {
    path: String,
}

impl Body {
    pub(super) fn tool(&self) -> Option<Update> {
        Some(match self {
            Self::CommandExecution { actions } => match actions.as_slice() {
                [Action::Read { name }] => Tool::Read.file("Read", Some(name)),
                [Action::ListFiles] => Tool::Folder.label("List files"),
                [Action::Search] => Tool::Search.label("Search files"),
                _ => Tool::Terminal.label("Run command"),
            },
            Self::FileChange { changes } => match changes.as_slice() {
                [change] => Tool::Edit.file("Edit", Some(&change.path)),
                [] => Tool::Edit.label("Edit files"),
                _ => Tool::Edit.label(&format!("Edit {} files", changes.len())),
            },
            Self::McpToolCall {
                server,
                tool,
                arguments,
            } => Tool::named(server.as_deref().unwrap_or_default(), tool, arguments),
            Self::CollabAgentToolCall { tool } => Tool::Agent.label(&humanize(tool)),
            Self::WebSearch => Tool::Web.label("Search the web"),
            Self::ImageView => Tool::Image.label("View image"),
            Self::ImageGeneration { .. } => Tool::Image.label("Generate image"),
            Self::Sleep => Tool::Wait.label("Wait"),
            _ => return None,
        })
    }
}
