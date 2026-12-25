# GitHub

Sign in with `gh auth login`. Map repositories to local checkouts in `~/.local/share/agent-bridge/integrations/github/config.json`. Create this file before [integration setup](../README.md) for GitHub alone.

```json
{"repos": {"owner/repo": "/absolute/path/to/repo"}}
```

Open a configured pull request in the paired browser. Start a comment, inline reply or review summary with `chat`. Publishing triggers the request. Agent handles inline comments before the review summary and posts replies as you.

Requests share context across the same pull request and run in order. Agent updates clean, detached worktrees to the PR head and reports conflicting local changes.
