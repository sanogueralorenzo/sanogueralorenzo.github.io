# Voice for Android

Use Android 17 or newer on arm64 or x86-64. Build with JDK 21, Android SDK 37.2, NDK 29.0.14206865 and stable Rust via rustup. For a sparse checkout include `voice/android`, `voice/native` and `voice/core`.

```sh
rustup target add aarch64-linux-android x86_64-linux-android
./gradlew :app:installDebug
```

## Keyboard dictation

Choose **Continue with ChatGPT**, allow microphone access and enable Voice under Android Accessibility. Use **Mic position** to align the overlay with the keyboard mic. No computer, pairing or Tailscale is needed.

Tap the keyboard mic and speak when four bars appear. Tap again to insert, hold to shorten or close the keyboard to discard. Tap during processing to cancel. Bouncing dots mean dictation and shrinking lines mean shortening. Audio goes to OpenAI. Shortening sends the transcript separately. Field contents stay on the phone.
