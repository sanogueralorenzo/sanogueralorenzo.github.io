# GitHub integration

![GitHub inline review with a quoted Codex reply](banner.png)

## Configure

During [setup](../README.md#setup), sign in with `gh auth login`.
Edit `~/.local/share/agent-bridge/integrations/github/config.json`
with each repository mapped to its local checkout or a subdirectory. Agents
start in the matching directory inside each PR worktree.

```json
{
  "repos": {
    "example-org/demo": "~/Projects/demo"
  }
}
```

## Usage

Open a pull request in Chrome or Edge. Publish a comment or reply starting
with a [command](../agents/README.md), such as `chat explain this` or
`claude review this`. You can also start a review summary with a command
when approving, commenting or requesting changes. Inline requests run first.
The summary reply links to the review in the PR conversation.

👀 marks queued and running requests. Replies appear as you.
From the paired browser, click **Codex ↗** or **Claude ↗** to open the desktop session.
In the PR conversation, **Request** links to the original comment or review.

Requests run in order in the [PR worktree](../README.md#worktrees).
Each agent shares one session across the PR conversation and inline threads
until the bridge restarts. Titles start as `PR: <pull request title>`.
Follow-ups preserve manual renames.

The first request includes the PR link. Each request includes unseen comments
from the same discussion, excluding the agent’s own replies. Inline discussions
also include the file location and diff snippet when available.

## Troubleshooting

Check the extension popup for pairing, repository configuration and GitHub
login status. Run `agent-bridge status` for the queue and latest error.
If delivery is uncertain, check the thread before retrying.
