# Agent Voice

Talk to OpenAI through an ephemeral Codex WebRTC session. Requires Node.js 22+, Git and the Codex CLI signed in with ChatGPT (`codex login`). Tested with Codex 0.179.0. The realtime protocol is experimental.

## Install or update

```sh
curl -fsSL https://raw.githubusercontent.com/sanogueralorenzo/sanogueralorenzo.github.io/main/agent-voice/install.sh | sh
```

From this directory run `./install.sh`. The command installs to `~/.local/bin/agent-voice`. Add `~/.local/bin` to your PATH if needed.

## macOS 14+

Install Xcode Command Line Tools (`xcode-select --install`). Run `agent-voice` or open `~/Applications/Agent Voice.app`. The app has no windows, Dock icon or menu. Allow Input Monitoring, then tap **Fn / Globe alone** and allow Microphone. Wait for the chime before speaking. Tap again to stop, even while connecting. Each call starts fresh. The microphone indicator appears during calls.

Check System Settings → Privacy & Security for either permission. If Fn stops working after an update, remove Agent Voice from Input Monitoring, add the installed app again, then quit and reopen it. If Globe also opens the emoji picker, optionally choose Do Nothing under Keyboard → Press 🌐 key to. Quit with `agent-voice stop` or Activity Monitor. For development use `make run`.

## Linux

Requires x86-64 or arm64, a systemd user session, npm and `pacat` (PulseAudio or PipeWire with PulseAudio support, e.g. `pulseaudio-utils` on Ubuntu). Bind the full path printed by the installer to a desktop shortcut. Use Fn if your keyboard exposes it, otherwise choose an available combination.

Run `agent-voice` to start or stop a call. Allow microphone access if prompted. Run `agent-voice stop` to end the user service. Nothing stays running between calls.
