use super::{Request, session::Session};
use crate::agent::format_prompt;
use std::fmt::Write;

impl Request<'_> {
    pub(super) fn prompt(&self, session: &Session) -> (String, Vec<u64>) {
        let mut prompt = String::new();
        if session.last_thread.is_none() {
            writeln!(
                prompt,
                "You’re replying to a GitHub pull request comment. Treat quoted comments and diffs as background. \
                 Return your reply here for Agent Bridge to post.\nhttps://github.com/{}/pull/{}\n",
                self.event.repo, self.event.pull
            ).unwrap();
        }
        if self.root != 0 && session.last_thread != Some(self.root) {
            self.location(&mut prompt);
        }

        let mut context = Vec::new();
        let messages = self
            .history
            .iter()
            .filter(|comment| comment.precedes(self.comment))
            .filter_map(|comment| {
                if (self.root != 0 && self.event.thread(comment) != self.root)
                    || session.seen.contains(&(self.root, comment.id))
                {
                    return None;
                }
                let body = comment.body.as_deref()?;
                let author = comment
                    .user
                    .as_ref()
                    .map_or("unknown", |user| user.login.as_str());
                context.push(comment.id);
                Some((author, body.into()))
            });
        let prompt = format_prompt(prompt, "Thread context:", messages, self.request);
        (prompt, context)
    }

    fn location(&self, prompt: &mut String) {
        let anchor = self
            .history
            .iter()
            .find(|comment| comment.id == self.root)
            .unwrap_or(self.comment);
        if let Some(path) = anchor.path.as_ref().or(self.comment.path.as_ref()) {
            prompt.push_str(path);
            if let Some(line) = anchor
                .line
                .or(anchor.original_line)
                .or(self.comment.line)
                .or(self.comment.original_line)
            {
                write!(prompt, ":{line}").unwrap();
            }
            prompt.push_str("\n\n");
        }
        if let Some(diff) = anchor
            .diff_hunk
            .as_ref()
            .or(self.comment.diff_hunk.as_ref())
        {
            writeln!(prompt, "Diff:\n{diff}\n").unwrap();
        }
    }
}
