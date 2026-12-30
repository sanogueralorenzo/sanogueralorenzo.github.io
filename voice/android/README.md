# Voice for Android

Voice requires Android 17 or newer (API 37+). It uses your keyboard’s mic for cloud dictation and works independently of Voice for Mac.

## Setup

1. Build with JDK 17 or newer and Android SDK 37.2, then run `./gradlew :app:installDebug`.
2. Open Voice, choose **Continue with ChatGPT**, authorize Codex in your browser and return to Voice.
3. Allow microphone access and enable Voice under **Settings → Accessibility**. Use **Mic position** to align the touch target with your keyboard’s mic. Portrait and landscape positions are saved separately.

Touch the mic. A line appears while the microphone starts. Speak when it turns into five dots. Tap again to insert the transcript or long-press to shorten it first. Close the keyboard to discard a recording. Tap while processing to cancel. Recordings stop at ten minutes.

During recording, the waveform moves from right to left and settles into five dots during pauses. Bouncing dots mean transcription. Shrinking lines mean Shorten. The indicator moves with the keyboard and stays hidden when idle.

## Data

Voice uploads the recording to ChatGPT’s `/backend-api/transcribe` endpoint. Shorten sends only the new transcript to GPT-6 Luna via `/backend-api/codex/responses` and falls back to the original if rewriting fails. These internal endpoints may change. Accessibility identifies the focused field and inserts text. Existing field contents stay on the phone.

Voice uses the [Codex browser sign-in flow](https://github.com/openai/codex/tree/rust-v0.180.0/codex-rs/login) with PKCE and identifies itself as `voice_android`. The app keeps credentials encrypted with Android Keystore and stores no dictation history. Sign out in Voice.
