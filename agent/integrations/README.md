# Slack and GitHub

Install Python 3.10+, Rust, Cargo and a C compiler on the Agent host. Run `agent integrations setup --workspace /path/to/project`, load the printed extension folder unpacked in Chrome or Edge, then run `agent start` and `agent integrations start`. Open the extension popup within ten minutes to pair.

Use [Slack](slack/README.md), [GitHub](github/README.md) or both. The extension and Git worktrees keep their installation path under `~/.local/share/agent-bridge`. Each integration is enabled by its own `integrations/<name>/config.json`. Move that file aside to disable it. The shared `config.json` maps keywords to commands. Setup defaults to Slack when neither is configured.

Use `agent integrations status` to check delivery and `agent integrations stop` before changing configuration. Restart integrations after edits. Replies post as you. Only enable trusted workspaces and repositories.
