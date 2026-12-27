# CLI adapters

Each `commands` entry in [config.json](../README.md#commands-and-files) has
`start` and `resume` argument arrays. Use `{session_id}` as a complete
argument in `resume` only. Arguments run directly,
without a shell, in the selected project directory. The prompt arrives on stdin
for both new and resumed requests.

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

The included Codex adapter runs one turn through a private stdio app-server and
closes it before returning so you can continue in the Codex app. It skips
streaming deltas, returns only the final answer and sets the selected directory
on both the chat and turn. Claude uses its native CLI with
`--resume` for follow-ups. Both preserve native model and permission settings.
