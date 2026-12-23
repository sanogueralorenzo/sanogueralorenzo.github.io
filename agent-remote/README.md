# Agent Remote

Speak or type a request from Android, iOS, desktop or the web. Your computer searches Codex for a matching thread and sends your words unchanged. Weak or tied matches start a new thread. Agent Remote shows only the latest turn.

## Host

Use Node 24+, a recent Codex CLI signed in with ChatGPT, and a running local Codex daemon on macOS or Linux. Run from this folder. New threads use the directory where you start the host. Set `AGENT_REMOTE_CWD` to an absolute path to choose another folder.

```sh
codex app-server daemon start
npm ci --prefix host --omit=optional --ignore-scripts
node host/server.mjs --tailscale
```

For a Mac background process until logout, use `node host/mac.mjs start --tailscale` instead of the last command. Use `node host/mac.mjs status` or `node host/mac.mjs stop`. Add `--claude` to opt into the installed Claude Code CLI.

## Pair

- **Phone or desktop** — Connect both devices to Tailscale. Run `node host/pair.mjs --tailscale` and paste the entire link in the app. The host binds HTTPS to its Tailscale IPv4 address on port 4189. The link includes its certificate, generated with OpenSSL 3.
- **Web** — Build the web client below. Run `node host/pair.mjs` and open the link in a current browser on the host. For another computer, forward port 4188 over SSH. A local-only host can omit `--tailscale`.

Pairing links expire after five minutes and work once. A paired device can run requests with your CLI’s permissions. Keep links private. Disconnect from the menu in the app or use `node host/pair.mjs revoke` to revoke all devices. Host credentials live in `~/.agent-remote`.

## Use

Opening the paired app starts listening. Tap the arrow to transcribe through ChatGPT and send, or cancel to discard the recording and type. Leaving the app cancels recording. Press **⌘/Ctrl + Enter** to send typed text.

Mention the project and task. Start with “New thread” to start fresh or “Last thread” to continue the most recent conversation. Use Back to ask about something else.

If another client holds the matched thread’s write lock, a home request starts a separate thread in the same folder. A new recording on the home screen replaces any draft.

While Codex works, type or dictate a correction and press **Steer** to keep it in the same turn. **Stop** interrupts the current turn.

Ask Codex to start or complete a goal. Tap an existing goal to edit, pause, resume or clear it. Pausing prevents the next turn.

## Build

Use JDK 21 and Android SDK 37.1. On macOS install Xcode and XcodeGen for iOS.

| Client | Command |
| --- | --- |
| Android | `./gradlew :android:installDebug` |
| Web | `./gradlew :shared:wasmJsBrowserDistribution` |
| Desktop | `./gradlew :shared:run` |
| macOS, Windows or Linux package | `./gradlew :shared:packageDistributionForCurrentOS` on that OS |
| iOS | `cd ios && xcodegen generate && open AgentRemote.xcodeproj` |
