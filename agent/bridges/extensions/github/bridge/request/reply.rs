use super::{Request, Runner, api};
use crate::agent::reply::quote_reply;

impl Request<'_> {
    pub(super) async fn reply(&self, runner: &Runner, keyword: &str) -> Result<(), String> {
        let comment = self.comment;
        let event = self.event;
        let root = self.root;
        let (previous, prompt, context) = {
            let session = self.session.lock().unwrap();
            let (prompt, context) = self.prompt(&session);
            (session.id.clone(), prompt, context)
        };
        let result = runner
            .commands
            .execute(
                agent_engine::Execution {
                    command: keyword,
                    prompt: self.worktree.prompt(prompt),
                    cwd: &self.worktree.directory,
                    session: previous.as_deref(),
                    title: self.title,
                },
                &runner.cancel,
                |id| self.session.lock().unwrap().id = Some(id.to_owned()),
            )
            .await;

        let destination = if root == 0 {
            event.timeline_endpoint()
        } else {
            format!("{}/comments/{root}/replies", event.pull_endpoint())
        };
        let reply = result.as_ref().ok();
        let label = reply
            .and_then(|reply| reply.author())
            .unwrap_or(keyword)
            .replace(
                |ch: char| !ch.is_ascii_alphanumeric() && !"-_".contains(ch),
                "",
            );
        let header = reply.and_then(|reply| reply.native_session()).map_or_else(
            || format!("**{label}**"),
            |id| {
                format!(
                    "[{label} ↗](#agent-bridge-session-{}-{id})",
                    label.to_ascii_lowercase()
                )
            },
        );
        let header = if root == 0 {
            format!("{header} · [Request]({})", comment.html_url)
        } else {
            header
        };
        let body = match &result {
            Ok(reply) => quote_reply(&header, &reply.answer),
            Err(error) => format!("{header}\n\n⚠️ {}", error.message),
        };
        let body = self.worktree.with_warning(body);
        if *runner.cancel.borrow() {
            return Err("GitHub queue stopped".into());
        }
        self.session.lock().unwrap().record(
            root,
            comment.request_id()?,
            context,
            reply.map(|r| r.session.as_str()),
        );
        let sent = tokio::select! {
            _=crate::agent::process::cancelled(&runner.cancel)=>return Err("GitHub queue stopped".into()),
            result=api::post(&destination, &body)=>result,
        }.map_err(
            |_| "GitHub reply could not be confirmed. Check the thread before retrying.",
        )?;
        runner.queue.lock().unwrap().replies += 1;
        self.session.lock().unwrap().seen.insert((root, sent));
        result
            .map(|_| ())
            .map_err(|_| format!("{label} returned an error on GitHub"))
    }
}
