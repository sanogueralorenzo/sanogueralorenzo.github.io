# Voice for Android

Voice uses the mic on your usual keyboard for cloud dictation. It works independently of Voice for Mac.

**Current limitation** — ChatGPT plan sharing rejects audio input, so dictation and Shorten cannot produce a transcript with this sign-in. Disable Voice in Android Accessibility to use your keyboard’s built-in mic.

## Setup

1. Build with JDK 17 or newer and Android SDK 37, then run `./gradlew :app:installDebug`.
2. Open Voice, choose **Continue with ChatGPT**, authorize plan usage in your browser and return to Voice.
3. Allow microphone access and enable Voice under **Settings → Accessibility**. Use **Mic position** to align the invisible touch target with your keyboard’s mic. Portrait and landscape positions are saved separately.

Tap the mic to start. Tap again to insert the transcript or hold to shorten it first. Close the keyboard to discard a recording. Tap while processing to cancel. Recordings stop at ten minutes.

## Data

Voice sends audio to the OpenAI Responses API when you finish. Shorten sends only the new transcript in a separate request and falls back to the original if rewriting fails. Voice uses Accessibility to identify the focused field and insert text. Existing field contents stay on the phone.

The app keeps credentials encrypted with Android Keystore and stores no dictation history. Sign out in Voice or manage access in [ChatGPT settings](https://chatgpt.com/settings/usage).
