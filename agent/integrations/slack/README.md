# Slack

Follow [integration setup](../README.md) and leave a signed-in Slack tab open. Send `chat summarize this` in a channel, DM or thread. Your own keyword-prefixed messages trigger Agent, including those sent on mobile. The eyes reaction marks pending work. Responses appear in the same thread. Send `chat stop` there to cancel outstanding requests for that keyword.

Edit `~/.local/share/agent-bridge/integrations/slack/config.json` to set the default directory and project aliases.

```json
{"workspace": "~", "projects": {"demo": "~/code/demo"}}
```

Follow-ups inherit the thread’s project. Each Git project gets a worktree per thread. Agent fast-forwards clean, detached worktrees from origin/main and preserves local changes.
