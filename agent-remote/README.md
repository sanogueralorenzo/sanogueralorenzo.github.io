# Agent Remote

Delegate to Codex from Android, iOS, desktop or the web. Agent Remote shows only the latest turn. A clear match resumes a thread, close matches offer a choice, and weak matches start fresh.

## Host

Use Node 24+, a recent Codex CLI signed in with ChatGPT, and a running local Codex daemon on macOS or Linux. Run from this folder.

```sh
codex app-server daemon start
npm ci --prefix host --omit=optional --ignore-scripts
node host/server.mjs --tailscale
```

For a Mac background process until logout, use `node host/mac.mjs start --tailscale` instead of the last command. Use `node host/mac.mjs status` or `node host/mac.mjs stop`.

## Commands, instances and projects

On Home, start a request with an agent, an instance, or both. For example, `claude work check the mobile login flow` selects Claude Work and the mobile project.

Save your own keywords and paths in `~/.agent-remote/config.json` on the host, then restart it. This example uses two projects and an optional work account for each CLI.

```json
{
  "commands": { "chat": "codex", "claude": "claude" },
  "defaultCommand": "chat",
  "instances": {
    "work": {
      "defaultCommand": "chat",
      "codex": "~/.codex-work",
      "claude": "~/.claude-work"
    }
  },
  "workspace": "~",
  "projects": { "mobile": "~/Projects/mobile", "api": "~/Projects/api" }
}
```

| Request | Agent | Project |
| --- | --- | --- |
| `Check the mobile login flow` | Codex (default) | mobile |
| `chat check the API response` | Codex | api |
| `claude check the API response` | Claude | api |
| `work check the mobile login flow` | Codex Work (work default) | mobile |
| `chat work check the API response` | Codex Work | api |
| `claude work check the mobile login flow` | Claude Work | mobile |

Leading keywords ignore case and override Settings. Without a prefix, the app uses your selection or `defaultCommand`. Each instance inherits the global default unless it defines its own. Replies stay with the open session.

The first whole project keyword outside links limits matching to that folder. Without a project keyword, new threads use `workspace` (your home directory here). If omitted, `workspace` defaults to `AGENT_REMOTE_CWD` or the host launch directory.

Mapping a command to Claude enables the installed Claude CLI. Sign in separately with `CODEX_HOME` or `CLAUDE_CONFIG_DIR` set to each instance folder. Start each Codex daemon, for example `CODEX_HOME="$HOME/.codex-work" codex app-server daemon start`. Restart the host after adding a home. Unavailable instances return an error.

## Pair

- **Phone or desktop** — Connect both devices to Tailscale. Run `node host/pair.mjs --tailscale` and paste the entire link in the app. The host binds HTTPS to its Tailscale IPv4 address on port 4189. The link includes its certificate, generated with OpenSSL 3.
- **Web** — Build the web client below. Run `node host/pair.mjs` and open the link in a current browser on the host. For another computer, forward port 4188 over SSH. A local-only host can omit `--tailscale`.

Pairing links expire after five minutes and work once. A paired device can run requests with your CLI’s permissions. Keep links private. Disconnect from the menu in the app or use `node host/pair.mjs revoke` to revoke all devices. Host credentials live in `~/.agent-remote`.

## Use

Home shows the three most recently updated conversations across providers. Swipe up above the input or tap the divider for pins and projects. Pull the divider down to collapse. Paired clients use the last layout you chose when they reopen.

The full list combines Codex desktop pins and Claude sessions tagged `pinned`. Tap a project name for older sessions. **Other** shows the newest unpinned session outside Home and Git repositories. A briefcase marks Work, a spinner means working, and a question mark means input is needed.

Tap a session to open its latest turn. Under a project, tap a command beside **+ New** to type or dictate there. An instance’s default agent uses the instance name alone. Send creates the session and skips automatic routing. Back returns to the list with your draft.

Tap the field to type or the mic to start recording. Tap the arrow to transcribe through ChatGPT and send. The × cancels recording and keeps your draft. Leaving the app cancels recording.

If a send loses its reply, the app checks whether the host received it. If delivery is still uncertain, the app keeps your draft and leaves the decision to retry to you.

On Android and iOS, allow notifications for approvals, failures and results while away. Tap an alert to open that task’s latest turn. Delivery depends on background access and can be delayed, especially on iOS.

On Android, share a link, screenshot or document into Agent Remote, then speak or type the request.

Share one PNG, JPEG, WebP, PDF, DOCX or text file up to 6 MB. Codex receives images directly. The host keeps shared documents in `~/.agent-remote/shared` for about a day. Reading them depends on the tools and permissions available to Codex.

Type or paste a link, then tap the mic to add speech. Tap the square to append the transcript for review or the arrow to send it directly. Link labels hide query strings and fragments but open the full URL. Ask “How’s that going?” to reopen the last task or “What are you working on?” for current activity. Both check Codex without starting a turn.

Mention the project and task. Say “New thread” to start fresh or “Last thread” to continue the most recent conversation. Back returns to automatic routing. If another client holds the write lock, a home request starts a separate thread in the same folder.

When Codex is working, **Queue** saves your message for the next turn and **Steer** changes the current one. A busy match waits for your choice. **Stop** interrupts the turn. Press **⌘/Ctrl + Enter** to send or steer typed text, or add **Shift** to queue.

## Build

Use JDK 21 and Android SDK 37.1. On macOS install Xcode and XcodeGen for iOS.

| Client | Command |
| --- | --- |
| Android (local, optimized) | `./gradlew :android:installOptimized` |
| Web | `./gradlew :shared:wasmJsBrowserDistribution` |
| Desktop | `./gradlew :shared:run` |
| macOS, Windows or Linux package | `./gradlew :shared:packageDistributionForCurrentOS` on that OS |
| iOS | `cd ios && xcodegen generate && open AgentRemote.xcodeproj` |
