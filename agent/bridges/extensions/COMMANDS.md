# Extension commands

Slack and GitHub share the `commands` in `~/.local/share/agent-bridge/config.json`.
Setup adds `chat` for Codex and `claude` for Claude when installed. Keywords are
case-insensitive. Changing a command starts a new session.

Declare the provider and account directory for each native command. A configuration with two Codex accounts looks like this.

```json
{
  "commands": {
    "chat": { "provider": "codex", "home": "~/.codex" },
    "work": { "provider": "codex", "home": "~/.codex-work" },
    "claude": { "provider": "claude", "home": "~/.claude" }
  }
}
```

Start each Codex home with its own daemon, for example
`CODEX_HOME="$HOME/.codex-work" codex app-server daemon start`.
Engine starts or resumes the session in the integration's working directory.
Every request names a command. The integration determines the project.

## Custom executables

A custom command has `start` and `resume` argument arrays. Use `{session_id}` as a complete
argument in `resume` only. Arguments run directly,
without a shell, in the selected project directory. The prompt arrives on stdin
for both new and resumed requests. For new sessions, the bridge passes the
Slack or GitHub title in `AGENT_BRIDGE_SESSION_TITLE`.

On stdout, return one JSON line with the final answer.

```json
{"session_id":"62deb2de-e9db-4172-b978-bdcb56b1aa86","answer":"Markdown answer","chat_url":"codex://threads/62deb2de-e9db-4172-b978-bdcb56b1aa86"}
```

`answer` must be nonempty and at most 12,000 characters. Use an optional
`chat_url` for the session. A `codex://` URL starts the quoted reply with a
**Codex ↗** link. Use `claude://resume?session=<session_id>` with the returned
Claude UUID to start it with a **Claude ↗** link. In Slack, an HTTP(S) URL adds a **chat**
link at the end of the first successful reply in the thread. The bridge trims
the answer to fit.

You can flush a session checkpoint before doing work.

```json
{"type":"session","session_id":"62deb2de-e9db-4172-b978-bdcb56b1aa86"}
```

This saves the native ID immediately without advancing completed thread context.
The final result and resumed requests must keep that ID. Only a successful turn
advances context. Failures can resume the saved session.

Limit stdout and stderr to 1 MiB each. Send diagnostics to stderr. On failure,
exit nonzero and optionally emit a final JSON error such as
`{"error":{"code":"auth_required","provider":"Codex"}}`.
The bridge uses known error codes to produce safe, actionable messages and never
posts raw process output. See [error codes](bridge/src/agent/errors.rs).
