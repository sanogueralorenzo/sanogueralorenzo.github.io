# GitHub integration

![GitHub inline review with a quoted Codex reply](banner.png)

Follow [Agent Bridge setup](../README.md#setup-or-update) and sign in with
`gh auth login`. Create `~/.local/share/agent-bridge/integrations/github/config.json`
with the GitHub repositories and local checkouts you want to use.

```json
{
  "repos": {
    "owner/repo": "/absolute/path/to/repo"
  }
}
```

Restart the bridge, reload the extension, and open a pull request in that browser.
Use the same configured keywords as Slack, such as `chat explain this` or
`claude review this`. A direct comment or reply runs when published. Pending
review comments run in order when you submit the review.

Each PR revision uses a separate Git worktree and keeps its own sessions.
Answers are posted as you in the inline thread or on the PR conversation.
Click **Codex ↗** or **Claude ↗** at the top of a reply to open its session
from the browser running the extension.
Open the extension popup to check GitHub readiness. The dot is green when the
bridge is reachable and paired, a repository is configured, and the `gh` login
check passes. Run `agent-bridge status` to see queued requests and the latest error.
