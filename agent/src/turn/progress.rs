use regex::Regex;
use std::sync::LazyLock;

pub fn commentary(text: String) -> Option<String> {
    static MARKER: LazyLock<Regex> =
        LazyLock::new(|| Regex::new(r"^ {0,3}::[a-zA-Z0-9_.-]+\{.*\}\s*$").unwrap());
    let text = if text.contains("::") {
        let mut fence = None;
        text.split_inclusive('\n')
            .filter(|line| {
                let trimmed = line.trim_start();
                if let Some(marker) = ["```", "~~~"].into_iter().find(|m| trimmed.starts_with(m)) {
                    fence = match fence {
                        None => Some(marker),
                        Some(m) if m == marker => None,
                        other => other,
                    };
                }
                fence.is_some() || !MARKER.is_match(line)
            })
            .collect()
    } else {
        text
    };
    (!text.trim().is_empty()).then_some(text)
}
