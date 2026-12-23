# Rex Notifications

Get Codex reply previews in [Rex](https://www.superlogical.com/rex) on macOS. Previews can appear on the lock screen.

## Built-in notifications

With the default shared Codex daemon, each terminal sends its own reply to Rex. Rex uses the existing tab title and session name. Replies can include Markdown.

Add these settings to the `[tui]` section of `$CODEX_HOME/config.toml` (normally `~/.codex/config.toml`) and start a new Codex session.

```toml
[tui]
notification_method = "osc9"
notification_condition = "always"
notifications = ["agent-turn-complete", "approval-requested"]
```

In **Rex → Settings → Notifications**, enable **Terminal notifications**. To avoid duplicate alerts, turn off **Program Activity → Done → Show system notifications**. This affects all programs in Rex.

## Optional plugin for standalone Codex

The plugin cleans up the tab title, strips Markdown and limits the preview to 150 characters. It needs Python 3 and a local Codex process in each tab. Use this option with the default TUI settings to avoid duplicate notifications.

```sh
codex plugin marketplace add sanogueralorenzo/sanogueralorenzo.github.io --sparse .agents/plugins --sparse rex
codex plugin add rex-notifications@sanogueralorenzo
codex --no-daemon
```

Trust the plugin’s `Stop` hook when prompted or review it in `/hooks`. Remove the plugin with `codex plugin remove rex-notifications@sanogueralorenzo`.
