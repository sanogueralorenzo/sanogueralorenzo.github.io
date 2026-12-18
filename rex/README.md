# Rex

Get a native macOS notification when Codex finishes a turn in [Rex](https://www.superlogical.com/rex). The title comes from the originating tab, with the Rex session name as a fallback. The preview shows up to 150 characters of the final reply.

> **Fix Bluetooth reconnection**<br>
> Fixed the reconnect loop and added three regression tests.

## Setup

Use zsh, Python 3.11+, and the Codex CLI. From this directory, run:

```sh
./install.sh
```

Open a new Rex tab. In Rex → Settings → Notifications, enable **Terminal notifications**. If you also get a generic alert, turn off notifications for **Program Activity → Done**. That setting affects all programs in Rex. Reply previews can appear on the lock screen.

The installer adds one line to `.zshrc` and copies the integration to `~/.local/share/rex-codex`. Only Rex shells wrap `codex`. The wrapper keeps approval alerts and forwards the original event to the `notify` command in the active Codex home's `config.toml`. It leaves Codex configuration files unchanged.

Run `./install.sh --uninstall` and open a new tab to remove the integration.
