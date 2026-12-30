# Voice for Android

Voice uses the mic on your usual keyboard for cloud dictation. It works independently of Voice for Mac.

## Setup

1. Build with JDK 17 or newer and Android SDK 37, then run `./gradlew :app:installDebug`.
2. Open Voice, choose **Continue with ChatGPT**, authorize Codex in your browser and return to Voice. If you used plan sharing, sign in again.
3. Allow microphone access and enable Voice under **Settings → Accessibility**. Use **Mic position** to align the invisible touch target with your keyboard’s mic. Portrait and landscape positions are saved separately.

Touch the mic to start recording immediately. On the second touch, release before 150 ms to insert the transcript or hold for 150 ms to shorten it. Close the keyboard to discard a recording. Tap while processing to cancel. Recordings stop at ten minutes.

## Data

Voice uploads the recording to ChatGPT’s `/backend-api/transcribe` endpoint. Shorten sends only the new transcript to GPT-6 Luna via `/backend-api/codex/responses` and falls back to the original if rewriting fails. These internal endpoints may change. Accessibility identifies the focused field and inserts text. Existing field contents stay on the phone.

Voice uses the [Codex browser sign-in flow](https://github.com/openai/codex/tree/rust-v0.180.0/codex-rs/login) with PKCE and identifies itself as `voice_android`. The app keeps credentials encrypted with Android Keystore and stores no dictation history. Sign out in Voice.
