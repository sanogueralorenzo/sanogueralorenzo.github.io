# Agent

Choose one bridge or install both. Each links the Rust Engine directly and owns its settings, installer and process.

| Area | Responsibility | Setup |
| --- | --- | --- |
| [Engine](engine) | Provider accounts, sessions, turn execution, progress, approvals and cancellation | `cd agent/engine && cargo build --locked` |
| [Web UI](bridges/web) | Browser chat, phone pairing, dictation and live voice | [Install Web UI](bridges/web/README.md#setup) |
| [Extensions](bridges/extensions) | Slack and GitHub triggers, local worktrees, thread context and replies | [Install Extensions](bridges/extensions/README.md#setup) |

The Web UI reads `~/.agent/config.json` and optionally uses Tailscale. Extensions reads `~/.local/share/agent-bridge/config.json` and its own integration files. To use the same CLI account in both, declare the same provider and home in each. Start one Codex app-server daemon per Codex home.

The planned Orchestrator would coordinate tasks across sessions. Future bridges could include a voice-only client, an Android app or an Android assistant.
