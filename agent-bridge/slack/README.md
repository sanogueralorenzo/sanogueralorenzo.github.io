# Slack integration

![Slack thread with a quoted Codex reply](banner.png)

Follow [Agent Bridge setup](../README.md#setup-or-update), then send
`Chat your request` for Codex or `claude your request` for Claude. Your own
keyword-prefixed messages trigger work in channels and DMs, including messages
sent from your phone. Listening is automatic and invisible while the bridge and Slack are open.

**👀** marks an accepted request until it finishes or is canceled. Start with two
configured keywords, such as `Chat claude`, to run both in parallel. 👀 stays
until both finish. Replies appear as you in the same thread, and errors identify
the command. Each successful Codex or Claude reply is a block quote
starting with a **Codex ↗** or **Claude ↗** link that opens the saved session on
the computer that ran the command. Follow-ups resume the session and include
newer thread context.

Send `<keyword> stop` in that thread to stop earlier requests sent with that keyword,
including queued work and replies that have not started sending. `Chat stop`
stops Codex; `claude stop` stops Claude. Other keywords are unaffected. The saved
session and project remain available for follow-ups; stopping does not undo
changes already made. Longer text such as `Chat stop using polling` goes to the
agent normally.

## Configure

Edit `~/.local/share/agent-bridge/integrations/slack/config.json`, then run
`agent-bridge stop` followed by `agent-bridge start`. Configure [agent commands](../README.md#commands-and-files)
separately.

Set `workspace` for the default directory and `projects` for aliases mapped to
project directories. The first alias in a request selects the project. Follow-ups
inherit the last project used in the Slack thread. Each provider and project pair
has its own native session in that thread. Follow-ups send the request and any
unseen Slack messages. Quotes use **User** for your messages, Slack IDs for other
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
project folders are saved for follow-ups. Uncertain sends are never retried
automatically. Only new Slack messages can start a request.

Run `agent-bridge status` for connection details and the last error.
Reopen the extension popup to check the current Slack connection. For an
expired login, run `codex login` or `claude auth login`. If another Codex client
owns the chat, finish or release its turn there before retrying from Slack.

Configuration and sessions stay in the private [application folder](../README.md#commands-and-files).
Slack authentication stays in the browser page. Its browser authentication and
event protocol are unofficial and may change.
