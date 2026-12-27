# Agent Bridge

Start a Codex or Claude session from Slack or GitHub and continue it in the desktop app.

[![Slack integration](slack/banner.png)](slack/README.md)

[![GitHub integration](github/banner.png)](github/README.md)

## Setup or update

On macOS or Linux, install Chrome 120+ or Edge, Git, Python 3.11+, Rust/Cargo, and a C
compiler. Install and sign in to Codex or Claude.

```sh
curl -fsSL https://raw.githubusercontent.com/sanogueralorenzo/sanogueralorenzo.github.io/main/agent-bridge/install.sh | sh
```

Open `chrome://extensions` or `edge://extensions`, enable **Developer mode**, and choose **Load unpacked**.
Select the extension folder printed during setup. Run `agent-bridge start` and
open the extension popup within ten minutes to pair.

With the default [Slack setup](slack/README.md), try `chat workspace say hello`
or `claude workspace say hello` in a self-DM. For pull requests, [configure GitHub](github/README.md).

Keep Developer mode enabled. `agent-bridge start` pulls updates for installer-managed
copies and uses local files for development checkouts. The extension stays at
`1.0.0`. A changed build hash triggers an automatic reload and reconnects open
Slack and GitHub PR tabs.
A running bridge picks up native binary changes on its next restart.
Upgrading from before 0.6.0 requires running the installer and reloading the extension once.

## Commands and files

```sh
agent-bridge start   # Start listening
agent-bridge stop    # Stop and cancel pending work
agent-bridge status  # Check the bridge and extension pairing
```

Start the bridge manually after login. The launcher is installed in
`~/.local/bin` and app data lives in `~/.local/share/agent-bridge`.

Both integrations use `commands` in `~/.local/share/agent-bridge/config.json`.
Setup adds `chat` for Codex and `claude` for Claude when installed. Keywords are
case-insensitive ASCII. See [CLI adapters](agents/README.md) for custom commands.

If your Slack config still contains `commands`, move that field into the top-level
`config.json` and change bundled adapter paths from `slack/agents/` to `agents/`
before updating. Changing a command starts a new session.
