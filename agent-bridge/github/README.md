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

Open a pull request in Chrome or Edge. Try `chat explain this`
or `claude review this` with your [configured keywords](../README.md#commands-and-files).
A direct comment or reply runs when published.
Start a review summary with a keyword when you choose **Approve**, **Comment**,
or **Request changes**. Inline requests run first, then the summary. The bridge
posts the summary reply in the PR conversation with a link to the review.

👀 marks each accepted comment while it waits or runs. The bridge removes
the reaction when all requested agents finish or the bridge stops.

The first request includes the PR link. Each agent receives your request
and any unseen comments from the same discussion, excluding its own replies.
When entering an inline discussion, the agent also receives the file location
and diff snippet when available.

Before each request, the bridge fast-forwards the PR’s worktree if it’s clean
and detached. If local work or diverging history prevents that, the reply
shows both commits and the reason.

Requests run in order. New Codex and Claude sessions use `PR: <pull request title>`.
Each agent shares one session across the PR conversation and inline threads
until the bridge restarts. Follow-ups preserve any manual rename.

Answers are posted as you. The bridge remembers handled requests in memory
until restart. If a send is uncertain, check the thread before making a new request.
Click **Codex ↗** or **Claude ↗** at the top of a reply to open its session
from the browser running the extension. In the PR conversation, **Request**
links to the original comment or review.
Open the extension popup to check GitHub readiness. The dot is green when the
bridge is reachable and paired, a repository is configured, and the `gh` login
check passes. Run `agent-bridge status` to see queued requests and the latest error.
