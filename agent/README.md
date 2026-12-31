# Agent

Install one or more bridges. Android and Mac each combine **Sessions**, **Voice** and **Settings** in one app. Voice needs a ChatGPT sign-in and internet access. You can dictate and shorten without pairing, Tailscale or Agent configuration.

| Area | Purpose |
| --- | --- |
| [Engine](engine) | Provider configuration, sessions, execution, approvals and cancellation |
| [Android](bridges/android) | Keyboard mic, assistant, dictation and optional paired sessions |
| [Mac](bridges/mac) | Menu bar shortcuts, dictation and local sessions |
| [Web UI](bridges/web) | Browser access, optional Tailscale and Web Push |
| [CLI](bridges/cli) | Terminal tasks and optional Android host |
| [Extensions](bridges/extensions) | Slack and GitHub triggers, local worktrees and replies |

Mac, Android and Web use the [same session interface](engine/sessions/web) and [controls](bridges/web/USAGE.md). Choose a chat to reply, approve an action, view progress or queue a follow-up. Delegating from Voice starts a new chat with the configured defaults unless you say a command or project.

Clients retain sign-in and pairing credentials. Drafts, recordings and optional transcript history stay in memory. Engine reads sessions from the provider CLIs on demand. The CLIs keep their own history. Attachments that require a file path use temporary files that expire after an hour.

## Session hosts

Mac, CLI and Web read `~/.agent/config.json`. Both defaults are required. Each project must exist.

```json
{
  "commands": { "chat": { "provider": "codex", "home": "~/.codex" } },
  "defaultCommand": "chat",
  "projects": { "home": "~/" },
  "defaultProject": "home"
}
```

Start `codex app-server daemon start` for each signed-in Codex home. For Claude session management on a Mac or Android host, install the SDK with `npm install --prefix "$HOME/.local/lib/agent" --no-save --legacy-peer-deps --ignore-scripts @anthropic-ai/claude-agent-sdk@0.3.358`.

Extensions uses its own settings in `~/.local/share/agent-bridge/`. Cross-session coordination is reserved for Orchestrator.
