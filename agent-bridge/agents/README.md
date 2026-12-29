# CLI adapters

Slack and GitHub share the `commands` in `~/.local/share/agent-bridge/config.json`.
Setup adds `chat` for Codex and `claude` for Claude when installed. Keywords are
case-insensitive. Changing a command starts a new session.

Each command has `start` and `resume` argument arrays. Use `{session_id}` as a complete
argument in `resume` only. Arguments run directly,
without a shell, in the selected project directory. The prompt arrives on stdin
for both new and resumed requests. For new sessions, the bridge passes the
Slack or GitHub title in `AGENT_BRIDGE_SESSION_TITLE`.

On stdout, return one JSON line:

```json
{"session_id":"native-session-id","answer":"Markdown answer","chat_url":"codex://threads/native-session-id"}
```

`answer` must be nonempty and at most 12,000 characters. Use an optional
`chat_url` for the session. A `codex://` URL starts the quoted reply with a
**Codex ↗** link. Use `claude://resume?session=<session_id>` with the returned
Claude UUID to start it with a **Claude ↗** link. In Slack, an HTTP(S) URL adds a **chat**
link at the end of the first successful reply in the thread. The bridge trims
the answer to fit.

Flush an optional session checkpoint before doing work:

```json
{"type":"session","session_id":"native-session-id"}
```

This saves the native ID immediately without advancing completed thread context.
The final result and resumed requests must keep that ID. Only a successful turn
advances context; failures can resume the saved session.

Limit stdout and stderr to 1 MiB each. Send diagnostics to stderr. On failure,
exit nonzero and optionally emit a final JSON error such as
`{"error":{"code":"auth_required","provider":"Codex"}}`.
The bridge uses known error codes to produce safe, actionable messages and never
posts raw process output. See [error codes](../bridge/src/agent/errors.rs).

The Codex adapter uses `codex exec` and `codex exec resume` with the saved thread ID.
Both pass `--json --skip-git-repo-check` so Codex can run outside Git with its
configured permissions. Only the final answer is posted. Use the reply link to
open the thread in the desktop app.
Exec can report a successful turn even when a tool was denied approval.
Claude uses `claude -p --output-format json` with `--resume` for follow-ups.
