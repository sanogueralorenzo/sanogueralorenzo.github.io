# Browser Hooks

Run Codex or Claude from sites you’re signed into. The [Slack hook](slack/README.md)
and [GitHub hook](github/README.md) listen for your keywords and reply as you.

## Setup or update

On macOS or Linux, install Chrome, Git, Python 3.11+, Rust/Cargo, and a C compiler.
Install and sign in to Codex or Claude.

```sh
curl -fsSL https://raw.githubusercontent.com/sanogueralorenzo/sanogueralorenzo.github.io/main/hooks/install.sh | sh
```

Run `browser-hooks start`. Within ten minutes, open `chrome://extensions`, enable
**Developer mode**, and use **Load unpacked** to select the folder printed during
setup. Open Slack and send `chat Reply with hello` or `claude Reply with hello`
in your self-DM. Keep Slack open while you want to receive replies.

To update, rerun the installer, start the bridge, reload Browser Hooks on the
Extensions page, then reload Slack. Setup preserves settings and saved sessions.

## Commands and files

```sh
browser-hooks start   # Start listening
browser-hooks stop    # Stop and cancel pending work
browser-hooks status  # Check the bridge and browser pairing
```

Start Browser Hooks manually after login. The launcher is installed in
`~/.local/bin` and app data lives in `~/.local/share/browser-hooks`.
