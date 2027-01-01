# Agent for Mac

Build on macOS 14 or newer with Xcode Command Line Tools, stable Rust and Node.js 22+ with npm. For a sparse checkout include `agent/bridges/mac`, `agent/engine` and `voice`.

Run `make` here and move `.build/Agent.app` to Applications. Quit Voice before opening Agent. The default signature is ad hoc. Rebuilding may require regranting permissions. To sign with your own identity use `make SIGN_IDENTITY="Apple Development"`.

## Voice

Install the [Codex CLI](https://developers.openai.com/codex/cli/), open the Agent menu bar icon and sign in with Codex. Allow microphone access. Allow Accessibility for global shortcuts and text insertion. Set the macOS Globe key to **Do Nothing** if it also triggers another action.

- Tap **Fn** to record, then **Fn** again to insert or **Fn + Control** to shorten first. **Esc** cancels. Ordinary dictation pauses while the ChatGPT desktop app is open.
- **Fn + Option** finishes a recording as a task. Press it twice to start and send a task without a text field.
- **Fn + Shift** starts a reply to the selected chat. Check the title above the Dock, speak, then press **Fn + Shift** again to send. **Esc** cancels. Switching chats before sending cancels delivery.

Four bars follow your voice. Bouncing dots mean dictation, shrinking lines mean shortening, and a chat bubble means a task or reply.

Voice uses the personal Codex login in `~/.codex`. Recordings go to OpenAI. Shortening sends the transcript separately. Recordings stop after ten minutes. If transcription or insertion fails, you have up to 30 seconds to retry or copy the text.

## Sessions

Follow [Session hosts](../../README.md#session-hosts) to enable local [chat controls](../web/USAGE.md) and delegation. The app starts its bundled Engine on loopback when needed. Neither a Web installation nor Agent CLI is required. Open **Sessions** or **Edit Configuration** from the menu bar. Allow macOS notifications for approvals and results while connected.
