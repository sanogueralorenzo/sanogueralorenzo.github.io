# Slack integration

![Slack thread with a quoted Codex reply](banner.png)

After [setup](../README.md#setup-or-update), start a request in a channel or DM
with one or two command keywords, a project, and a prompt. Only your own
messages trigger work, including those sent from your phone.

- `chat workspace fix login` asks Codex to work in the setup directory.
- `chat claude mobile fix login` runs both providers in parallel on the configured `mobile` project.
- `chat try again` reuses the last project once the thread has a saved session.
- `chat fix mobile` is ignored in a new thread. In an established thread, it sends
  “fix mobile” to the current project.

Only the word immediately after the commands can select a project. The bridge
removes the command and project prefix before sending the prompt. It silently
ignores incomplete requests and new requests without a matching project.

👀 stays on an accepted message until all requested agents finish or are canceled.
Replies appear as you in the same thread. Click **Codex ↗** or **Claude ↗** to
open the saved session on the computer running the bridge.

Send `chat stop` or `claude stop` in the thread to cancel that command’s earlier
requests, including queued work and unsent replies. Stopping preserves the
session, project and changes already made.

## Configure

Edit `~/.local/share/agent-bridge/integrations/slack/config.json`, then run
`agent-bridge stop` followed by `agent-bridge start`. Configure [agent commands](../README.md#commands-and-files)
separately.

When `projects` is empty, use `workspace` as the project name. Otherwise use
an alias from `projects`, such as `mobile` in `{"mobile": "~/Projects/mobile"}`.
Use distinct names for commands and projects. Both match case-insensitively.

Each provider and project pair has its own native session in the thread.
Follow-ups include unseen Slack messages. The bridge strips command and project
prefixes from earlier requests it recognizes, leaving edited messages and
ordinary conversation intact. Quotes use **User** for your messages, Slack IDs for other
participants, and **Codex** or **Claude** for agent replies. Mentions retain their
Slack IDs and quoted messages omit timestamps. Native models and permissions are
preserved. Requests have no overall time limit.

Each Slack thread reuses one worktree per Git project. Before each request,
the bridge fetches `origin/main` and fast-forwards a clean, detached worktree.
When local work or diverging history prevents an update, the reply shows
both revisions and the reason. Paired agents share one refresh.

## Recovery and troubleshooting

Accepted work continues if Slack closes or reloads while the bridge is running.
Reopening the same Slack workspace/account delivers pending replies. Stopping the
bridge or rebooting discards pending work and unsent replies. Session mappings and
project folders are saved for follow-ups. To recognize the last 8,192 accepted
requests across restarts, the bridge saves fingerprints and prefix lengths
without saving message text. Uncertain sends are never retried
automatically. Only new Slack messages can start a request.

Run `agent-bridge status` for connection details and the last error.
Reopen the extension popup to check the current Slack connection. For an
expired login, run `codex login` or `claude auth login`. If another Codex client
owns the chat, finish or release its turn there before retrying from Slack.

Configuration and sessions stay in the private [application folder](../README.md#commands-and-files).
Slack authentication stays in the browser page. Its browser authentication and
event protocol are unofficial and may change.
