# Slack integration

![Slack thread with a quoted Codex reply](banner.png)

## Configure

During [setup](../README.md#setup), edit
`~/.local/share/agent-bridge/integrations/slack/config.json`.
Map each project name to an existing folder. Git is optional.

```json
{
  "projects": {
    "demo": "~/Projects/demo"
  }
}
```

Use lowercase project names distinct from [command keywords](../agents/README.md).
Messages match both case-insensitively.

## Usage

Start a request in a channel or DM with one or two command keywords, a project,
and a prompt. Only your own messages trigger work, including those sent from
your phone.

- `chat demo fix login` asks Codex to work on `demo`.
- `chat claude demo fix login` runs both providers in parallel on `demo`.
- `chat try again` reuses the thread’s project, even while the first request is queued or running.
- `chat fix login` is ignored in a new thread. In an established thread, it sends
  “fix login” to the current project.

Only the word immediately after the commands can select a project. The bridge
removes the prefix from the current request and keeps earlier user messages
as written in the quoted thread history. It silently ignores incomplete
requests and new requests without a matching project.

👀 stays on an accepted message until all requested agents finish or are canceled.
Replies appear as you in the same thread. Click **Codex ↗** or **Claude ↗** to
open the saved session on the computer running the bridge.

Send `chat stop` or `claude stop` in the thread to cancel that command’s earlier
requests, including queued work and unsent replies. Stopping preserves the
session, project and changes already made.

Each provider and project pair has its own native session in the thread.
New Codex and Claude sessions use `Slack: <first sentence>` from your request,
excluding URLs. Titles are capped at 80 characters. Link-only requests use
`Slack: Shared link`.
Follow-ups include unseen Slack messages. Quotes use **User** for your
messages, Slack IDs for other participants, and **Codex** or **Claude** for
agent replies. Mentions retain their Slack IDs and quoted messages omit
timestamps. Native models and permissions are preserved. Requests have no
overall time limit.

Outside Git, agents work directly in the selected folder. Changes affect the
original files.

For Git projects, each Slack thread gets its own worktree. Before each request,
the bridge fetches `origin/main` and fast-forwards a clean, detached worktree.
When local work or diverging history prevents an update, the reply shows
both revisions and the reason. Paired agents share one refresh.

## Recovery and troubleshooting

Accepted work continues if Slack closes or reloads while the bridge is running.
Reopening the same Slack workspace/account delivers pending replies. Stopping the
bridge discards pending work, unsent replies, and thread mappings. After a restart,
include the project again, even in an existing thread, for example `chat demo continue`.
Uncertain sends are never retried automatically.

Run `agent-bridge status` for connection details and the last error.
Reopen the extension popup to check the current Slack connection. For an
expired login, run `codex login` or `claude auth login`. If another Codex client
owns the chat, finish or release its turn there before retrying from Slack.

Configuration stays in the private [application folder](../README.md#commands-and-files).
Slack authentication stays in the browser page. Its browser authentication and
event protocol are unofficial and may change.
