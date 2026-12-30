# Agent CLI

Run one task in a new session from a terminal or [Voice](../../../voice). The local build uses Engine directly and opens no listening port.

## Setup

Install stable Rust, a C compiler and a signed-in Codex or Claude Code CLI on macOS or Linux. Add `~/.local/bin` to your PATH.

```sh
git clone --depth 1 --filter=blob:none --sparse https://github.com/sanogueralorenzo/sanogueralorenzo.github.io.git agent-cli
git -C agent-cli sparse-checkout set agent/engine agent/bridges/cli
cd agent-cli/agent/bridges/cli
./install.sh
```

Create `~/.agent/config.json` if you haven't already. Both defaults are required. Each project points to an existing folder.

```json
{
  "commands": { "chat": { "provider": "codex", "home": "~/.codex" } },
  "defaultCommand": "chat",
  "projects": { "home": "~/" },
  "defaultProject": "home"
}
```

Start `codex app-server daemon start` for each Codex home. Run `agent-run "chat home list the projects in this folder"`. Say or type the command and project in either order. Omitted keywords use the configured defaults. Type `allow` or `deny` for approvals and press Ctrl+C to stop. The final reply includes a session link.

## Android host

Install with `./install.sh --remote` and use a private IP address reachable from your phone. For example, run these on the host.

```sh
agent-run pair 192.168.1.20:4177
agent-run serve
```

Paste the entire private code into **Pair Agent** in Voice. The code pins the TLS certificate and grants access to run tasks with your CLI permissions. Keep it secret. Voice sends the transcript over the encrypted connection. Neither Web UI nor Tailscale is required.

Keep the host running. Disconnecting requests cancellation. To revoke all codes, stop the host with Ctrl+C and run `agent-run pair` again with the address. Pair your phone again before use.
