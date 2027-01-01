# Agent for Android

Use Android 17 or newer on arm64 or x86-64. Build with JDK 21, Android SDK 37.2, NDK 29.0.14206865, Node.js 22+ with npm and stable Rust via rustup. For a sparse checkout include `agent/bridges/android`, `agent/engine/sessions/web` and `voice`.

```sh
rustup target add aarch64-linux-android x86_64-linux-android
./gradlew :app:installDebug
```

## Keyboard dictation

Tap **⋮** at the top right to open **Settings**. Choose **Continue with ChatGPT**, allow microphone access and enable Agent under Android Accessibility. Use **Mic position** to align the overlay with the keyboard mic. No computer, pairing or Tailscale is needed.

Tap the keyboard mic and speak when four bars appear. Tap again to insert, hold to shorten or close the keyboard to discard. Bouncing dots mean dictation and shrinking lines mean shortening. Audio goes to OpenAI. Shortening sends the transcript separately. Field contents stay on the phone.

## Sessions

Set up the [CLI host](../cli#android-host). In **Sessions**, choose **Pair Agent**, paste the private code and allow local network access if prompted. You can use [chat controls](../web/USAGE.md) without signing into Voice. Allow notifications for approvals and results while connected. To unpair, use **Settings → Forget computer**.

## Voice tasks

Pair a computer and sign in to ChatGPT. For a new task, choose Agent as the default digital assistant and use your phone’s assistant gesture, or long-press the Agent icon and drag **Delegate** to your home screen. The shortcut works with your current assistant.

Speak when **Listening** appears. Tap **Send task**. The chat bubble stays visible until Sessions opens for progress, approvals and follow-ups. Cancel or leave before sending to discard the recording. Delegation uses the microphone without keyboard Accessibility access.

To reply from anywhere, edit Quick Settings and add **Agent reply**. Select a chat in Sessions, tap the tile, check the title and speak. Tap **Send reply** to continue that chat. Switching chats before sending cancels delivery. The tile works with your existing assistant and needs no keyboard Accessibility access.
