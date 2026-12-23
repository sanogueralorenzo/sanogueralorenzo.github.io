# Agent Remote

Use your computer’s Codex sessions from Android, iOS, desktop or the web. A new message replaces the visible turn. Swipe or use the arrows to revisit up to 50 turns seen in this app session. Drafts and earlier turns stay in memory. Codex keeps its own history.

## Host

Use Node 24+, a recent Codex CLI signed in with ChatGPT, and a running local Codex daemon on macOS or Linux. Run from this folder.

```sh
codex app-server daemon start
npm ci --prefix host --omit=optional --ignore-scripts
node host/server.mjs --tailscale
```

For a Mac background process until logout, use `node host/mac.mjs start --tailscale` instead of the last command. Use `node host/mac.mjs status` or `node host/mac.mjs stop`. Add `--claude` to opt into the installed Claude Code CLI.

## Pair

- **Phone or desktop** — Connect both devices to Tailscale. Run `node host/pair.mjs --tailscale` and paste the entire link in the app. The host binds HTTPS to its Tailscale IPv4 address on port 4189. The link includes its certificate, generated with OpenSSL 3.
- **Web** — Build the web client below. Run `node host/pair.mjs` and open the link in a current browser on the host. For another computer, forward port 4188 over SSH. A local-only host can omit `--tailscale`.

Pairing links expire after five minutes and work once. A paired device can run requests with your CLI’s permissions. Keep links private. Disconnect from the computer name in the app or use `node host/pair.mjs revoke` to revoke all devices. Host credentials live in `~/.agent-remote`.

## Use

Search the 100 most recent sessions per provider or press **+** to choose a working folder and start one. Tap the title to rename or archive a Codex session. Press **⌘/Ctrl + Enter** to send. Tap the microphone to dictate, then the checkmark to review before sending. Recordings go through your host to ChatGPT’s transcription endpoint using the host’s Codex login.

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
