# Agent Bridge

Start a Codex or Claude session from Slack or GitHub and continue it in the desktop app.

[![Slack hook](slack-banner.png)](slack/README.md)

[![GitHub hook](github-banner.png)](github/README.md)

## Setup or update

On macOS or Linux, install Chrome, Git, Python 3.11+, Rust/Cargo, and a C compiler.
Install and sign in to Codex or Claude.

```sh
curl -fsSL https://raw.githubusercontent.com/sanogueralorenzo/sanogueralorenzo.github.io/main/agent-bridge/install.sh | sh
```

Run `browser-hooks start`. Within ten minutes, open `chrome://extensions`, enable
**Developer mode**, and use **Load unpacked** to select the folder printed during
setup. Open Slack and send `chat Reply with hello` or `claude Reply with hello`
in your self-DM. Keep Slack open while you want to receive replies.

To update, rerun the installer, start the bridge, reload Browser Hooks on the
Extensions page, then reload Slack or GitHub. Settings and saved sessions live outside the checkout.

## Commands and files

```sh
browser-hooks start   # Start listening
browser-hooks stop    # Stop and cancel pending work
browser-hooks status  # Check the bridge and browser pairing
```

Start the bridge manually after login. The launcher is installed in
`~/.local/bin` and app data lives in `~/.local/share/browser-hooks`.
