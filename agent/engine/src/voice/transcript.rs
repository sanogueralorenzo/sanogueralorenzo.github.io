pub fn prompt(text: String) -> String {
    spoken(&text).unwrap_or(text)
}

fn spoken(text: &str) -> Option<String> {
    let body = text
        .trim()
        .strip_prefix("<realtime_delegation>")?
        .strip_suffix("</realtime_delegation>")?;
    let (source, rest) = body.split_once("<input>")?;
    let (input, rest) = rest.split_once("</input>")?;
    let spoken = if source.trim() == "<source>transcript_tail_flush</source>" {
        rest.trim()
            .strip_prefix("<transcript_delta>")
            .and_then(|s| s.strip_suffix("</transcript_delta>"))
            .unwrap_or_default()
    } else {
        input
    };
    let spoken = if spoken.starts_with("user:") || spoken.starts_with("assistant:") {
        spoken
            .lines()
            .rev()
            .find_map(|line| line.strip_prefix("user:"))
            .unwrap_or_default()
    } else {
        spoken
    };
    Some(
        spoken
            .trim()
            .replace("&lt;", "<")
            .replace("&gt;", ">")
            .replace("&amp;", "&"),
    )
}
