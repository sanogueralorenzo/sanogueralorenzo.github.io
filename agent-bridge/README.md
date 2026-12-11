# Agent Bridge

Start a Codex or Claude session from Slack or GitHub and continue it in the desktop app.

[![Slack integration](slack/banner.png)](slack/README.md)

[![GitHub integration](github/banner.png)](github/README.md)

## Setup or update

Install Git, Python 3.11+, Rust/Cargo, and a C compiler. Use Chrome 140+ on macOS
or Linux, or Safari 26+ on macOS. Install and sign in to Codex or Claude.

```sh
curl -fsSL https://raw.githubusercontent.com/sanogueralorenzo/sanogueralorenzo.github.io/main/agent-bridge/install.sh | sh
```

- **Chrome** — Open `chrome://extensions`, enable **Developer mode**, and choose
  **Load unpacked**. Select the extension folder printed during setup.
- **Safari** — Run `agent-bridge setup --safari` or replace `| sh` above with
  `| sh -s -- --safari` for a single install. Choose **Enable in Safari**, turn
  on Agent Bridge, and allow access on Slack and GitHub. The app stays in
  `~/Applications`. Setup requires a [signed Safari release](safari/README.md)
  for the current extension version.

Run `agent-bridge start` and open the extension popup within ten minutes to pair.
You only need to pair once per browser.

Open Slack and send `Chat Reply with hello` or `claude Reply with hello`
in your self-DM. Keep Slack open while you want to receive replies.

To update, rerun the installer and start the bridge. Setup updates an installed
Safari app automatically. In Chrome, reload the extension. Refresh Slack or GitHub
afterward. Settings and saved sessions live outside the checkout.

## Commands and files

```sh
agent-bridge start   # Start listening
agent-bridge stop    # Stop and cancel pending work
agent-bridge status  # Check the bridge and extension pairing
```

Start the bridge manually after login. The launcher is installed in
`~/.local/bin` and app data lives in `~/.local/share/agent-bridge`.
