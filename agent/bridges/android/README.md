# Agent for Android

Use Android 17 or newer on arm64 or x86-64. Build with JDK 21, Android SDK 37.2, NDK 29.0.14206865, Node.js 22+ with npm and stable Rust via rustup. For a sparse checkout include `agent/bridges/android`, `agent/engine/sessions/web` and `voice`.

```sh
rustup target add aarch64-linux-android x86_64-linux-android
./gradlew :app:installDebug
```

## Keyboard dictation

In **Settings**, choose **Continue with ChatGPT**, allow microphone access and enable Agent under Android Accessibility. Use **Mic position** to align the overlay with the keyboard mic. No computer, pairing or Tailscale is needed.

Tap the keyboard mic and speak when five dots appear. Tap again to insert, hold to shorten or close the keyboard to discard. Audio goes to OpenAI. Shortening sends the transcript separately. Field contents stay on the phone.

## Sessions

Set up the [CLI host](../cli#android-host). In **Sessions**, choose **Pair Agent**, paste the private code and allow local network access if prompted. You can use [chat controls](../web/USAGE.md) without signing into Voice. Allow notifications for approvals and results while connected. To unpair, use **Settings → Forget computer**.

Once paired, swipe up from the keyboard mic during a recording to send a task. Sessions opens for approvals, progress and follow-ups. Selecting Agent as your Android assistant also opens Sessions.
