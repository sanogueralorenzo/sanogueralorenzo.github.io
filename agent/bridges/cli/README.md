# Agent CLI

Run one task in a new session from a terminal or host [Android Sessions](../android). The local build uses Engine directly and opens no listening port.

## Setup

Install stable Rust, a C compiler and a signed-in Codex or Claude Code CLI on macOS or Linux. Add `~/.local/bin` to your PATH.

```sh
git clone --depth 1 --filter=blob:none --sparse https://github.com/sanogueralorenzo/sanogueralorenzo.github.io.git agent-cli
git -C agent-cli sparse-checkout set agent/engine agent/bridges/cli voice/core
cd agent-cli/agent/bridges/cli
./install.sh
```

Follow [Session hosts](../../README.md#session-hosts) to configure projects and accounts. Run `agent-run "chat home list the projects in this folder"`. Say or type the command and project in either order. Omitted keywords use the configured defaults. Type `allow` or `deny` for approvals and press Ctrl+C to stop. The final reply includes a session link.

## Android host

Install with `./install.sh --remote` and use a private IP address reachable from your phone. For example, run these on the host.

```sh
agent-run pair 192.168.1.20:4177
agent-run serve
```

In Agent on Android, open **Sessions → Pair Agent** and paste the entire private code. It pins the TLS certificate and grants access to session history, files and commands with your CLI permissions. Keep it secret. Local Wi-Fi works directly. A private VPN such as Tailscale can also connect the devices.

Keep the host running. Sessions can continue when the phone disconnects. Stop a turn with its square button. Revoke the code by stopping the host and running `agent-run pair` again. Start the host and pair the phone with the new code.
