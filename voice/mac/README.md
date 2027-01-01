# Voice for Mac

Build on macOS 14 or newer with Xcode Command Line Tools and stable Rust. For a sparse checkout include `voice/mac`, `voice/native` and `voice/core`.

Run `make` here and move `.build/Voice.app` to Applications. The default signature is ad hoc. Use `make SIGN_IDENTITY="Apple Development"` to keep a consistent signature across updates.

Install the [Codex CLI](https://developers.openai.com/codex/cli/) and sign in with ChatGPT from the Voice menu. Allow Microphone and Accessibility. Set the macOS Globe key to **Do Nothing** if it triggers another action.

Tap **Fn** to record, then **Fn** again to insert or **Fn + Control** to shorten first. **Esc** cancels. Recording stops after ten minutes. Fn pauses while the ChatGPT desktop app is open.

Voice uses the Codex login in `~/.codex`. It sends audio to OpenAI and sends the transcript separately for shortening. If transcription or insertion fails, you have up to 30 seconds to retry or copy the text.
