pub struct Reply {
    pub session: String,
    pub answer: String,
    pub author: Option<String>,
}

pub fn quote_reply(header: &str, answer: &str) -> String {
    let body = answer.replace('\n', "\n> ");
    format!("> {header}\n>\n> {body}")
}
