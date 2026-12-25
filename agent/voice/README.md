# Voice

Start Agent and sign in to Codex with ChatGPT. Run `agent voice setup`, then `agent voice`. The helper uses experimental Codex WebRTC for audio. Spoken requests and answers appear in Agent. Use `agent voice stop` to quit.

On macOS 14+, install Xcode Command Line Tools. Grant the helper Input Monitoring, tap Fn or Globe alone and allow Microphone. Wait for the chime, then speak. Tap again to end the call.

On Linux x86-64 or arm64, install npm and pacat and use a systemd user session. Bind `agent voice` to a desktop shortcut to toggle calls.
