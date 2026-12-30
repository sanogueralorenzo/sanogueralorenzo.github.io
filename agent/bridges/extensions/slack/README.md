# Slack integration

![Slack thread with a quoted Codex reply](banner.png)

## Configure

During [setup](../README.md#setup), edit
`~/.local/share/agent-bridge/integrations/slack/config.json`.
Map each project name to an existing folder. Git is optional.

```json
{
  "projects": {
    "demo": "~/Projects/demo"
  }
}
```

Use lowercase project names distinct from [command keywords](../agents/README.md).
Messages match both case-insensitively.

## Usage

Keep Slack open in the paired browser. Only your messages trigger work,
including messages you send from your phone.

- `chat demo fix login` asks Codex to work on `demo`.
- `chat claude demo fix login` runs both agents in parallel.
- `chat try again` reuses the thread’s project, even while the first request is queued or running.
- `chat stop` or `claude stop` cancels that command’s earlier requests in the thread,
  including queued work and unsent replies. The session and local changes remain.

Put the project immediately after the command keywords. The bridge ignores
incomplete prompts and new threads without a matching project.

👀 marks accepted messages until all requested agents finish or stop.
Replies appear as you in the thread. Click **Codex ↗** or **Claude ↗** to
open the saved session on the bridge computer.

Each agent gets one session per project in a thread. Titles use
`Slack: <first sentence>` without URLs, capped at 80 characters.
Link-only prompts use `Slack: Shared link`. Follow-ups include unseen
thread messages with speaker labels. Agents keep their native permissions.

Git projects use a [worktree](../README.md#worktrees) per thread.
Paired agents share one refresh. Outside Git, agents edit the original files.

## Recovery

If Slack closes, accepted work continues while the bridge runs. Reopen the
same workspace and account to receive pending replies. Check the thread before
retrying an uncertain send. After a bridge restart, include the project again,
for example `chat demo continue`.

Check the extension popup and run `agent-bridge status` for the latest error.
For expired logins, run `codex login` or `claude auth login`. If another Codex
client owns the chat, finish its turn before retrying.

Slack authentication stays in the browser page. The integration uses
unofficial Slack APIs that may change.
