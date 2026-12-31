# Agent for Android

Use Android 17 or newer on arm64 or x86-64. Build with JDK 21, Android SDK 37.2, NDK 29.0.14206865, Node.js 22+ with npm and stable Rust via rustup. For a sparse checkout include `agent/bridges/android`, `agent/engine/sessions/web` and `voice`.

```sh
rustup target add aarch64-linux-android x86_64-linux-android
./gradlew :app:installDebug
```

## Voice

Choose **Continue with ChatGPT**, sign in on this phone and allow microphone access. Tap **Record** and choose **Dictate** or **Shorten**. Both work without a computer, pairing, Tailscale or Accessibility.

For keyboard dictation, enable Agent under Android Accessibility. In Agent, use **Settings → Mic position** to align the control with the keyboard mic. Tap to record and speak when five dots appear. Tap again to insert, hold to shorten, or close the keyboard to discard.

Audio goes to OpenAI and shortening sends the transcript separately. Field contents stay on the phone. History starts off. Enable it in **Settings** to keep up to 50 transcripts in memory. Stopping Agent clears the transcripts. Sign-in, pairing, mic position, swipe, alerts and the history preference survive restarts.

## Sessions

Set up the [optional CLI host](../cli#android-host). In **Sessions**, choose **Pair Agent**, paste the private code and allow local network access if prompted. Pairing enables [chat controls](../web/USAGE.md) without signing into Voice. **Settings** lets you forget the computer or enable alerts while the app is connected.

Choose **Record → Delegate** to start a task. To launch Voice from Android, select Agent as your digital assistant where supported. You can also enable **Swipe up** in Settings and swipe up from the keyboard mic during a recording. The task opens in Sessions for approvals, progress and follow-ups.
