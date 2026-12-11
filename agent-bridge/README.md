# Agent Bridge

Start a Codex or Claude session from Slack or GitHub and continue it in the desktop app.

[![Slack integration](slack/banner.png)](slack/README.md)

[![GitHub integration](github/banner.png)](github/README.md)

## Setup or update

On macOS or Linux, install Chrome 120+, Git, Python 3.11+, Rust/Cargo, and a C
compiler. Install and sign in to Codex or Claude.

```sh
curl -fsSL https://raw.githubusercontent.com/sanogueralorenzo/sanogueralorenzo.github.io/main/agent-bridge/install.sh | sh
```

Open `chrome://extensions`, enable **Developer mode**, and choose **Load unpacked**.
Select the extension folder printed during setup. Run `agent-bridge start` and
open the extension popup within ten minutes to pair.

Try `Chat Reply with hello` or `claude Reply with hello` in a [Slack](slack/README.md)
self-DM, or [configure GitHub](github/README.md) to use pull requests.

To update, rerun the installer, start the bridge, reload Agent Bridge in
`chrome://extensions`, then refresh Slack or GitHub. Settings and saved sessions
live outside the checkout.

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
