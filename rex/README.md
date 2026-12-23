# Rex Notifications

A Codex plugin for [Rex](https://www.superlogical.com/rex) on macOS. When Codex finishes a reply, Rex shows the tab title and up to 150 characters of the reply. Previews can appear on the lock screen.

## Setup

With Python 3 and the Codex CLI installed, run these commands in Rex.

```sh
codex plugin marketplace add sanogueralorenzo/sanogueralorenzo.github.io --sparse .agents/plugins --sparse rex
codex plugin add rex-notifications@sanogueralorenzo
codex --no-daemon
```

Trust the plugin’s `Stop` hook when prompted, or review it in `/hooks`. Use `codex --no-daemon` in each tab so the hook runs in the terminal that owns the conversation. A shared Codex server can retain another tab’s environment.

In **Rex → Settings → Notifications**, enable **Terminal notifications**. To avoid duplicate alerts, turn off **Program Activity → Done → Show system notifications**. This affects all programs in Rex.

Remove the plugin with `codex plugin remove rex-notifications@sanogueralorenzo`.
