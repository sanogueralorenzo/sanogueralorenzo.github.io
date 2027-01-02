# Agent

Install each bridge independently with Engine. Use [Web](bridges/web) for Sessions on desktop and mobile. [Voice](../voice) is a separate dictation app for Mac and Android.

| Area | Purpose |
| --- | --- |
| [Engine](engine) | Provider configuration, sessions, execution, approvals and cancellation |
| [Plugins](plugins) | Optional [Thread Naming](plugins/thread-naming) and [Next Turn](plugins/next-turn) executables |
| [Web UI](bridges/web) | Browser access, optional Tailscale and Web Push |
| [CLI](bridges/cli) | Terminal tasks |
| [Extensions](bridges/extensions) | Slack and GitHub triggers, local worktrees and replies |

Use the [Web controls](bridges/web/USAGE.md) to dictate, reply, approve actions and queue follow-ups. Paired browsers share the selected chat. Drafts stay in memory.

Engine fetches history from the provider CLIs as needed and releases idle views and connections. Closing a view leaves tasks, approvals and queued follow-ups running. Temporary attachments stay available until their turn ends or the queued message is removed. The CLIs keep their own history.

## Session hosts

CLI and Web read `~/.agent/config.json`. Set `defaultCommand` and `defaultProject`. Each project must exist. Web dictation can optionally use a fixed account via `defaultVoice`.

```json
{
  "commands": { "chat": { "provider": "codex", "home": "~/.codex" } },
  "defaultCommand": "chat",
  "projects": { "home": "~/" },
  "defaultProject": "home"
}
```

Start `codex app-server daemon start` for each signed-in Codex home.

Extensions uses its own settings in `~/.local/share/agent-bridge/`.
