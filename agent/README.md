# Agent

Install any combination of bridges. Each links the Rust Engine directly and owns its settings, installer and process.

| Area | Responsibility | Setup |
| --- | --- | --- |
| [Engine](engine) | Provider accounts, sessions, turn execution, progress, approvals and cancellation | `cd agent/engine && cargo build --locked` |
| [CLI](bridges/cli) | Terminal tasks, Mac delegation and optional paired Android host | [Install CLI](bridges/cli/README.md#setup) |
| [Web UI](bridges/web) | Browser chat, phone pairing, dictation and live voice | [Install Web UI](bridges/web/README.md#setup) |
| [Extensions](bridges/extensions) | Slack and GitHub triggers, local worktrees, thread context and replies | [Install Extensions](bridges/extensions/README.md#setup) |

CLI and Web UI read `~/.agent/config.json`. Web UI optionally uses Tailscale. Extensions reads `~/.local/share/agent-bridge/config.json` and its own integration files. To use the same CLI account across bridges, declare the same provider and home in each. Start one Codex app-server daemon per Codex home.

The planned Orchestrator would coordinate tasks across sessions.
