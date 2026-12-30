# Voice for Mac

Tap **Fn** to start recording. When you're done, tap **Fn** to insert the transcript or **Fn + Control** to shorten it first. Press **Esc** to cancel. Voice pauses ordinary dictation while the ChatGPT desktop app is running.

Shortening sends the transcript to GPT-6 Luna on Fast using your Codex login. It cuts filler and repetition while keeping your tone and meaning. Each rewrite runs in a temporary session with dedicated instructions, no project context and no tools. If the rewrite fails or takes over 30 seconds, Voice uses the original transcript.

## Setup

Requires macOS 14 or later, Xcode Command Line Tools and the [Codex CLI](https://developers.openai.com/codex/cli/). Run `make` in this directory and open `.build/Voice.app`. For a permanent installation, move it to Applications before granting permissions.

1. Click the waveform in the menu bar. If prompted, choose **Log in** and finish Codex sign-in in the browser.
2. Choose **Allow Accessibility** for global key detection and text insertion, then **Allow Microphone** for recording.
3. If macOS also reacts to Fn, set **System Settings → Keyboard → Press 🌐 key to → Do Nothing**.

## Delegate

Install [Agent CLI](../../agent/bridges/cli) to enable **Fn + Option**. Use it to finish a recording or press it twice to start and finish a task without a text field. Press Esc to discard. Voice sends the original transcript to a new Agent session. The floating panel shows progress, approvals, Stop and the session link.

## Data and permissions

Voice uses the default personal Codex profile at `~/.codex`, regardless of the active terminal’s account. Each recording starts a local Codex helper for authorization and optional shortening. It closes after dictation or cancellation. Voice reuses the HTTP session with cookies and caching disabled. The ChatGPT transcription endpoint is internal and may change.

Audio is recorded in a private temporary directory, removed when recording ends and sent to OpenAI for transcription. Recordings stop after ten minutes. Failed uploads can be retried for 30 seconds. Voice keeps no history. Voice uses the focused app’s Paste command, then restores the clipboard unless you copied something else. If focus or clipboard contents change during transcription, use the pill’s Copy button or the Voice menu to recover your text.

The default build is ad hoc signed. Rebuilding may require granting permissions again. To use a local signing identity, run `make -B SIGN_IDENTITY="Apple Development"`.
