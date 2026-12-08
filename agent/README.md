# Agent

![Agent — a coordinator with read-only file access delegates work to workers and reviews their results](docs/banner.png)

A local assistant that runs independent tasks in parallel, waits for dependencies, and preserves conversations and progress across restarts.

**Setup (Node 26+)**

```bash
cd agent
npm ci --ignore-scripts
mkdir -p "$HOME/.local/bin"
ln -s "$PWD/src/service.ts" "$HOME/.local/bin/agent"
agent start
```

Install and sign in to at least one CLI on the Agent host with `codex login`, `claude auth login`, or `agy acp --login`. Open `http://127.0.0.1:4180` or run `npm run terminal` from `agent` while the service is running. Both clients share conversations and provider settings.

Keep `~/.local/bin` on your `PATH`. `agent start` runs Agent in the background. Use `agent status` to check it and `agent stop` to shut it down. Background output goes to `~/.agent/service.log`.

For native app control, install Codex Computer Use in the desktop app.

[Usage](docs/usage.md) · [Headless setup](docs/headless.md) · [Development](docs/development.md)
