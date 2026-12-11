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

Run `agent-bridge start` and load the extension folder printed during setup
within ten minutes.

- In **Chrome**, open `chrome://extensions`, enable **Developer mode**, and choose
  **Load unpacked**.
- In **Safari**, enable **Show features for web developers** under
  **Safari → Settings → Advanced**. Go to **Settings → Developer → Add Temporary
  Extension**, select the folder, and grant Agent Bridge access on Slack and
  GitHub. Safari removes the temporary install when it quits or after 24 hours.
  Restart the bridge before adding it again to renew pairing.

Open Slack and send `Chat Reply with hello` or `claude Reply with hello`
in your self-DM. Keep Slack open while you want to receive replies.

To update, rerun the installer, start the bridge, reload Agent Bridge on the
Extensions page, then reload Slack or GitHub. Settings and saved sessions live outside the checkout.

## Commands and files

```sh
agent-bridge start   # Start listening
agent-bridge stop    # Stop and cancel pending work
agent-bridge status  # Check the bridge and extension pairing
```

Start the bridge manually after login. The launcher is installed in
`~/.local/bin` and app data lives in `~/.local/share/agent-bridge`.
