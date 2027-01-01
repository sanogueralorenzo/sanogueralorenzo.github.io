# Agent CLI

Run one task in a new session from a terminal. The CLI uses Engine directly and opens no listening port.

## Setup

Install stable Rust, a C compiler and a signed-in Codex or Claude Code CLI on macOS or Linux. Add `~/.local/bin` to your PATH.

```sh
git clone --depth 1 --filter=blob:none --sparse https://github.com/sanogueralorenzo/sanogueralorenzo.github.io.git agent-cli
git -C agent-cli sparse-checkout set agent/engine agent/bridges/cli
cd agent-cli/agent/bridges/cli
./install.sh
```

Follow [Session hosts](../../README.md#session-hosts) to configure projects and accounts. Run `agent-run "chat home list the projects in this folder"`. Type the command and project in either order. Omitted keywords use the configured defaults. Type `allow` or `deny` for approvals and press Ctrl+C to stop. The final reply includes a session link.
