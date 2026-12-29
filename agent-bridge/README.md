# Agent Bridge

Start a Codex or Claude Code session from Slack or GitHub and continue it in the desktop app.

## Setup

On macOS or Linux, install Chrome 120+ or Edge, Git, Python 3.11+, Rust with Cargo,
and a C compiler. Install and sign in to Codex or Claude Code.

1. Run the installer from any directory.

   ```sh
   curl -fsSL https://raw.githubusercontent.com/sanogueralorenzo/sanogueralorenzo.github.io/main/agent-bridge/install.sh | sh
   ```

2. Open `chrome://extensions` or `edge://extensions`, enable **Developer mode**,
   and select **Load unpacked**. Choose the extension folder printed by the installer
   and keep Developer mode enabled.
3. Configure at least one integration. Edit the corresponding file under
   `~/.local/share/agent-bridge/` and replace the example paths with your own.
   Leave the file for any unused integration unchanged.

   - [Slack example](slack/README.md#configure) — map project names to local folders in `integrations/slack/config.json`.
   - [GitHub example](github/README.md#configure) — map repositories to local Git checkouts in `integrations/github/config.json`.

4. Run `agent-bridge start` and open the extension popup within ten minutes to pair.
5. With the example project, send yourself `chat demo say hello` in Slack or
   comment `chat summarize this PR` on a GitHub pull request. Use `claude`
   instead of `chat` for Claude Code.

## Commands and files

```sh
agent-bridge start   # Start the bridge and check for updates
agent-bridge status  # Check the bridge and extension pairing
agent-bridge stop    # Stop the bridge and cancel pending work
```

Start the bridge after login. To apply updates or config changes, wait for
requests to finish, then stop and start the bridge. Add `~/.local/bin` to
your `PATH` if the command isn't found.

The bridge keeps session IDs and handled requests in memory. Restarting it
starts fresh conversations on the next request. Your existing chats remain
in Codex and Claude, and local worktrees stay on disk.

Both integrations share [commands](agents/README.md) in `~/.local/share/agent-bridge/config.json`.
Setup adds `chat` for Codex and `claude` for Claude Code when installed.

## Worktrees

Before each Git request, the bridge fast-forwards a clean, detached worktree
to the PR head for GitHub or `origin/main` for Slack. If local changes, a
checked-out branch or diverging history prevent the update, the bridge keeps
the current files and reports both revisions and the reason in its reply.

[![Slack integration](slack/banner.png)](slack/README.md)

[![GitHub integration](github/banner.png)](github/README.md)
