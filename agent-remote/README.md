# Agent Remote

Delegate to Codex or Claude Code from Android, iOS, desktop or the web. Agent Remote shows only the latest turn. A clear match resumes a thread, close matches offer a choice, and weak matches start fresh.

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

Prefixes ignore case and override Settings. Without a prefix, the app uses your selection or `defaultCommand`. Here `work` and `chat work` both select Codex Work. An instance inherits the global default unless it defines its own.

The first whole project keyword outside links limits matching to that folder. Without a project keyword, new threads use `workspace` (your home directory here). If omitted, `workspace` defaults to `AGENT_REMOTE_CWD` or the host launch directory.

Mapping a command to Claude enables the installed Claude CLI. Sign in separately with `CODEX_HOME` or `CLAUDE_CONFIG_DIR` set to each instance folder. Start each Codex daemon, for example `CODEX_HOME="$HOME/.codex-work" codex app-server daemon start`. Restart the host after adding a home. Unavailable instances return an error.

## Pair

- **Phone or desktop** — Connect both devices to Tailscale. Run `node host/pair.mjs --tailscale` and paste the entire link in the app. The host binds HTTPS to its Tailscale IPv4 address on port 4189. The link includes its certificate, generated with OpenSSL 3.
- **Web** — Build the web client below. Run `node host/pair.mjs` and open the link in a current browser on the host. For another computer, forward port 4188 over SSH. A local-only host can omit `--tailscale`.

Pairing links expire after five minutes and work once. A paired device can run requests with your CLI’s permissions. Keep links private. Disconnect from the menu in the app or use `node host/pair.mjs revoke` to revoke all devices. Host credentials live in `~/.agent-remote`.

With `--tailscale`, the host tries to reconnect a stopped Tailscale client at startup and resumes HTTPS when the address returns. Paired Android devices request a connection on open if no VPN is active. On iOS, create a Shortcuts **App** automation for opening Agent Remote, choose **Run Immediately**, and add Tailscale’s **Connect** action.

## Use

- **Resume** returns to the last conversation on this device or browser tab. Go back to Home to start there next time.
- **Home** opens with the latest three conversations. Swipe up or tap the divider to expand. Use the tabs above the composer for **Recent**, **All**, or **Other** (unconfigured folders). Recent and All show pins first. Pull down at the top to collapse.
- **Home** refreshes on open or resume. While the host is managing work, it streams changes to the list, including approval requests and completions. Home and conversation streams close when idle or offscreen.
- **Settings → Recent window** defaults to 12 hours. Choose 6, 12, 24, or 48 hours on each device.
- **New conversation** — Tap **+**, keep the default provider or choose another, then tap a folder. Sending starts a fresh thread there. Unsent replies stay with their original threads.
- **Routing** uses the request on Home. “New thread” starts fresh and “Last thread” resumes the latest. An open conversation keeps its provider and folder. If another client holds the write lock, an automatic match starts separately in that folder.
- **Dictation** uses ChatGPT. The arrow sends, × cancels, and the square appends speech to existing text for review. Leaving the app cancels recording.
- **Delivery** checks for a receipt after a lost response. Unconfirmed messages stay in the draft. Allow mobile notifications for results and approvals while away. Tap to open the task. Background delivery can be delayed.
- **Codex goals** — Type or dictate a request such as “Set a goal to fix the failing build.” When Codex creates the goal, it appears above the composer. Use **Pause** or **Resume** there. Tap the objective to edit or end it. Pausing or ending leaves the current turn running.
- **Codex queue** — Send with the arrow or ⌘/Ctrl + Enter. Follow-ups queue while Codex works. Tap the text to edit, the trash icon to cancel, or **Steer** to use it immediately. Editing leaves the queue running. If the message starts, **Use as draft** moves your edit to an empty composer. The square or **+ → Stop task** stops the current turn and keeps pending messages.
- **Status** — “How’s that going?” and “What are you working on?” check progress without starting a turn.
- **Codex attachments** — Tap **+** to record **Audio**, capture a photo or **Video** on supported devices, choose photos and videos from **Gallery**, or select an existing recording or document from **Files**. Stop an audio recording to attach it. The composer mic still dictates text.
- **Limits** — Send one file with a message. The audio recorder stops and attaches the clip after two minutes. Audio and video files can be up to 24 MB. PNG, JPEG, WebP, PDF, DOCX and text files can be up to 6 MB. Clips and documents stay in `~/.agent-remote/shared` for about a day and require host file access. Android also accepts shared links and files.

## Mock model

Install the host dependencies above and run these commands from `agent-remote`.

```sh
./gradlew :shared:wasmJsBrowserDistribution
npm --prefix host run mock
```

Open the printed controls URL and click **Open Agent Remote**. Send a message in the new tab. The real Codex app server waits for your local reply. Set the delay and pace, then press **Stream**. Use **Finish** to release the rest or **Fail** to interrupt. **Drop connections** cuts client streams while Codex keeps working.

**Request approval** asks to run `node --version`. **Goal tools** lets you create or complete a goal. After a tool runs, stream or finish the next reply in the panel.

For a separate test device, use `npm --prefix host run mock -- --tailscale` and **Copy device link**. Only the app endpoint is shared. Keep your everyday client paired to its normal host. Dictation is disabled. Ctrl+C removes the isolated workspace, sessions and pairing.

## Build

Use JDK 21 and Android SDK 37.1. On macOS install Xcode and XcodeGen for iOS.

| Client | Command |
| --- | --- |
| Android (local, optimized) | `./gradlew :android:installOptimized` |
| Web | `./gradlew :shared:wasmJsBrowserDistribution` |
| Desktop | `./gradlew :shared:run` |
| macOS, Windows or Linux package | `./gradlew :shared:packageDistributionForCurrentOS` on that OS |
| iOS | `cd ios && xcodegen generate && open AgentRemote.xcodeproj` |
