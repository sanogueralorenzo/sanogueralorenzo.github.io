# Slack browser hook

Follow [Browser Hooks setup](../README.md#setup-or-update), then send
`chat your request` for Codex or `claude your request` for Claude. Your own
keyword-prefixed messages trigger work in channels and DMs, including messages
sent from your phone. Listening is automatic and invisible while the bridge and Slack are open.

**👀** stays on the request. Replies appear as you in the same thread. The first
successful reply in the thread includes a **codex** link if Codex handled it.
Claude replies include a **claude** link. Open these links on the computer that
ran the command to continue the saved session in the desktop app. Follow-ups in
Slack resume the native session and include newer thread context.

Send `<keyword> stop` in that thread to stop earlier requests sent with that keyword,
including queued work and replies that have not started sending. `chat stop`
stops Codex; `claude stop` stops Claude. Other keywords are unaffected. The saved
session and project remain available for follow-ups; stopping does not undo
changes already made. Longer text such as `chat stop using polling` goes to the
agent normally.

## Configure

Edit `~/.local/share/browser-hooks/hooks/slack/config.json`, then run
`browser-hooks stop` followed by `browser-hooks start`. Keywords in `commands`
use ASCII and ignore case. Setup creates `chat` and/or `claude` for installed
CLIs. See [custom adapters](docs/adapters.md) for other commands.

Set `workspace` for the default directory and `projects` for aliases mapped to
project directories. The first alias in a request selects the project; follow-ups
inherit it. Switching provider or project starts a session with full thread
context. Native models and permissions are preserved; requests have no overall
time limit.

## Recovery and troubleshooting

Accepted work continues if Slack closes or reloads. Reopening the same Slack
workspace/account delivers pending replies. Bridge restarts preserve queued work,
unsent replies and session IDs. Interrupted turns are reported; send a follow-up
in the thread to continue. Uncertain sends are never retried automatically;
messages missed while offline are not replayed.

Run `browser-hooks status` for connection details and the last error.
Failures also explain the next step in the Slack thread and popup tooltip. For an
expired login, run `codex login` or `claude auth login`. If another Codex client
owns the chat, finish or release its turn there before retrying from Slack.

Configuration and sessions stay in the private [application folder](../README.md#commands-and-files).
Slack authentication stays in the browser page. Its browser authentication and
event protocol are unofficial and may change.
