# Agent Bridge

Start a Codex or Claude session from Slack or GitHub and continue it in the desktop app.

[![Slack integration](slack/banner.png)](slack/README.md)

[![GitHub integration](github/banner.png)](github/README.md)

## Setup

On macOS or Linux, install Chrome 120+ or Edge, Git, Python 3.11+, Rust with Cargo,
and a C compiler. Install and sign in to Codex or Claude Code.

1. Run the installer from the folder you want to use as your default Slack
   workspace. This folder can be outside Git.

   ```sh
   curl -fsSL https://raw.githubusercontent.com/sanogueralorenzo/sanogueralorenzo.github.io/main/agent-bridge/install.sh | sh
   ```

2. Open `chrome://extensions` or `edge://extensions`. Enable **Developer mode**,
   select **Load unpacked**, and choose the extension folder the installer printed.
   Keep Developer mode enabled.
3. Run `agent-bridge start` and open the extension popup within ten minutes to pair.
4. In [Slack](slack/README.md), send yourself `chat workspace say hello` for Codex
   or `claude workspace say hello` for Claude. For pull requests, [set up GitHub](github/README.md).

## Commands and files

```sh
agent-bridge start   # Start the bridge and check for updates
agent-bridge status  # Check the bridge and extension pairing
agent-bridge stop    # Stop the bridge and cancel pending work
```

Start the bridge after login. To update a running bridge, wait for requests to
finish, then stop and start it. The installer puts the launcher in `~/.local/bin`.
Add that directory to your `PATH` if needed.

Settings and sessions live in `~/.local/share/agent-bridge`. Both integrations
use [commands](agents/README.md) from `config.json` in that folder.
