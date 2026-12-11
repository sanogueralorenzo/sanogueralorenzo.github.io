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

Open Slack and send `Chat Reply with hello` or `claude Reply with hello`
in your self-DM. Keep Slack open while you want to receive replies.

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
