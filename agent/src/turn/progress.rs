use regex::Regex;
use serde::Serialize;
use serde_json::Value;
use std::sync::LazyLock;

#[derive(Clone, Copy, Serialize)]
#[serde(rename_all = "camelCase")]
pub enum Tool {
    Browser,
    Terminal,
    Read,
    Edit,
    Search,
    Folder,
    Web,
    Image,
    Agent,
    Plan,
    Wait,
    Other,
}

#[derive(Clone, Serialize)]
#[serde(untagged)]
pub enum Update<T = String> {
    Text(T),
    Call { tool: Tool, title: T },
}

impl Update {
    pub fn preview(&self) -> Update<&str> {
        match self {
            Self::Text(text) => Update::Text(&text[..text.floor_char_boundary(512)]),
            Self::Call { tool, title } => Update::Call { tool: *tool, title },
        }
    }
}

impl Tool {
    pub fn label(self, text: &str) -> Update {
        Update::Call {
            tool: self,
            title: super::title(text),
        }
    }

    pub fn file(self, action: &str, path: Option<&str>) -> Update {
        let name = path
            .and_then(|p| p.rsplit(['/', '\\']).next())
            .filter(|s| !s.is_empty());
        self.label(&format!("{action} {}", name.unwrap_or("file")))
    }

    pub fn named(server: &str, name: &str, input: &Value) -> Update {
        let (server, name) = name
            .strip_prefix("mcp__")
            .and_then(|s| s.rsplit_once("__"))
            .unwrap_or((server, name));
        let field = |key: &str| {
            input
                .get(key)
                .and_then(Value::as_str)
                .filter(|s| !s.trim().is_empty())
        };
        let title = field("title");
        if matches!(
            server,
            "cua_repl" | "mcp__cua_repl" | "browser" | "playwright" | "chrome-devtools"
        ) {
            return Self::Browser.label(title.unwrap_or("Browser activity"));
        }
        let path = field("file_path").or_else(|| field("path"));
        match name {
            "Read" | "read_file" => Self::Read.file("Read", path),
            "Edit" | "MultiEdit" | "NotebookEdit" | "edit_file" => Self::Edit.file("Edit", path),
            "Write" | "write_file" => Self::Edit.file("Write", path),
            "Bash" | "PowerShell" | "exec_command" => {
                Self::Terminal.label(field("description").unwrap_or("Run command"))
            }
            "Grep" | "Glob" | "search_files" => Self::Search.label("Search files"),
            "LS" | "list_directory" => Self::Folder.label("List files"),
            "WebSearch" | "web_search" => Self::Web.label("Search the web"),
            "WebFetch" | "web_fetch" => Self::Browser.label("Read web page"),
            "Task" | "Agent" => Self::Agent.label(field("description").unwrap_or("Delegate task")),
            "TodoWrite" | "update_plan" => Self::Plan.label("Update plan"),
            "Sleep" | "sleep" => Self::Wait.label("Wait"),
            "view_image" => Self::Image.label("View image"),
            "apply_patch" => Self::Edit.label("Edit files"),
            _ => match title {
                Some(title) => category(name).label(title),
                None => category(name).label(&humanize(name)),
            },
        }
    }
}

fn category(name: &str) -> Tool {
    match name.split(['-', '_', '.']).next().unwrap_or_default() {
        "browser" | "playwright" => Tool::Browser,
        "shell" | "terminal" | "command" => Tool::Terminal,
        "read" => Tool::Read,
        "edit" | "patch" | "write" => Tool::Edit,
        "search" | "grep" => Tool::Search,
        "web" => Tool::Web,
        "image" => Tool::Image,
        "agent" | "subagent" => Tool::Agent,
        "plan" | "goal" => Tool::Plan,
        "wait" => Tool::Wait,
        _ => Tool::Other,
    }
}

pub fn humanize(name: &str) -> String {
    static BOUNDARY: LazyLock<Regex> = LazyLock::new(|| Regex::new(r"([a-z0-9])([A-Z])").unwrap());
    let words = BOUNDARY
        .replace_all(name, "$1 $2")
        .replace(['_', '-', '.', '/'], " ");
    let mut letters = words.trim().chars();
    let Some(first) = letters.next() else {
        return "Tool call".into();
    };
    format!(
        "{}{}",
        first.to_uppercase(),
        letters.as_str().to_lowercase()
    )
}

fn directive(line: &str) -> Option<Update> {
    let (name, fields) = line
        .trim()
        .strip_prefix("::")?
        .strip_suffix('}')?
        .split_once('{')?;
    if name.is_empty()
        || !name
            .chars()
            .all(|c| c.is_ascii_alphanumeric() || matches!(c, '-' | '_' | '.'))
    {
        return None;
    }
    static TITLE: LazyLock<Regex> = LazyLock::new(|| {
        Regex::new(r#"(?:^|\s)(?:title|label)\s*=\s*("(?:\\.|[^"\\])*"|'[^']*')"#).unwrap()
    });
    let title = TITLE.captures(fields).and_then(|m| {
        let value = &m[1];
        if value.starts_with('\'') {
            Some(value[1..value.len() - 1].to_owned())
        } else {
            serde_json::from_str::<String>(value).ok()
        }
    });
    Some(
        category(name).label(
            &title
                .filter(|s| !s.trim().is_empty())
                .unwrap_or_else(|| humanize(name)),
        ),
    )
}

pub fn commentary(updates: &mut Vec<Update>, text: String) {
    if text.trim().is_empty() {
        return;
    }
    if !text.contains("::") {
        updates.push(Update::Text(text));
        return;
    }
    let mut start = 0;
    let mut offset = 0;
    let mut fence = None;
    for line in text.split_inclusive('\n') {
        let trimmed = line.trim_start();
        if let Some(marker) = ["```", "~~~"].into_iter().find(|m| trimmed.starts_with(m)) {
            fence = match fence {
                None => Some(marker),
                Some(m) if m == marker => None,
                other => other,
            };
        } else if fence.is_none()
            && !line.starts_with("    ")
            && !line.starts_with('\t')
            && let Some(call) = directive(line)
        {
            let before = &text[start..offset];
            if !before.trim().is_empty() {
                updates.push(Update::Text(before.into()));
            }
            updates.push(call);
            start = offset + line.len();
        }
        offset += line.len();
    }
    if start == 0 {
        updates.push(Update::Text(text));
    } else if !text[start..].trim().is_empty() {
        updates.push(Update::Text(text[start..].into()));
    }
}
