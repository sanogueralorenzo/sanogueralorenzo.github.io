# Voice

Voice supports Android and macOS. [Voice for Mac](mac/) uses the personal Codex login for cloud transcription.

## Android

Android offers private, local dictation through either the keyboard you already use or the optional
compact Voice keyboard.

The product is built around a simple pipeline:

`capture audio -> transcribe with Moonshine -> apply an edit command or insert text`

When an input already contains text, Voice recognizes three case-insensitive commands. Periods
and commas added by transcription are ignored when matching them:

- `clear`
- `delete milk`
- `replace milk with oat milk`

## Structure

- `android/` contains the Android product UI, existing-keyboard microphone overlay, and compact
  voice keyboard.
- [`mac/`](mac/) contains the macOS menu bar app.

## Development

```shell
cd voice/android
./gradlew :app:installDebug
```
