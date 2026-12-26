# Agent

Chat with your local Codex or Claude Code CLI in a desktop or mobile browser. Agent Bridge stays independent.

On macOS or Linux, install stable Rust, OpenSSL development files, pkg-config, Node.js 22+ with npm, and a signed-in Codex CLI. From this directory run the following with `~/.local/bin` on your PATH.

```sh
./install.sh
codex app-server daemon start
agent start
agent pair
```

Open the single-use link within five minutes. A paired device has access to your CLI’s permissions. Use `agent pair revoke` to disconnect all devices. Use `agent status` and `agent stop` to manage the host.

For a phone, connect both devices to the same tailnet with MagicDNS and HTTPS enabled. Stop the local host, run `agent start --tailscale`, then `agent pair --tailscale`. Open the link in your phone browser. For an installed web app, add the site to your home screen and paste a fresh link inside it.

Agent opens on the latest exchange. Tap the microphone to dictate or the phone to call Codex in the selected chat. Speak over a reply to interrupt it. Mute with the mic or hang up with the red button or Escape. Switching chats or hiding the page ends the call.

Tap the keyboard to write. The microphone also works inside the writing box. The pill shrinks when you dismiss the keyboard with an empty draft. Tap the page icon to switch chats. **Recent** shows the last 12 hours with projects expanded. **All** starts with projects collapsed. **Other** lists chats outside configured projects. Use **⋮ → Pin conversation** to keep a chat above the projects in Recent and All. Choose **Show history** to see earlier turns in the current chat. Final replies support Markdown, links, images and highlighted code. Tap to load images from external sites. Messages continue the latest exchange. Use Reply on an earlier message to continue it. Thumbs-up sends “Yes, go ahead.” Queued follow-ups appear above the composer. Edit or remove a message there, or use its up arrow to steer the running Codex task. Type `/goal` followed by an objective to set a Codex goal.

The conversation header shows the provider, title and configured project or working folder. Hover over a reply or tap it to reveal actions. The header activity indicator opens work in other chats. Tap a progress preview to read the full update.

Pins use Codex’s Pinned section and Claude Code’s `pinned` session tag. Agent leaves other sections and tags untouched. The installer adds the Claude Agent SDK for local tag changes.

Run `agent voice` to talk in the latest Codex chat in the current folder, or start a new one if there is none. Use `agent voice <thread-id>` to choose a chat. Press Ctrl+C to hang up. CLI audio requires macOS 14+ with Xcode Command Line Tools or Linux with `pacat` (PulseAudio or PipeWire).

Calls use the experimental Codex WebRTC protocol and require ChatGPT sign-in. Only one Agent call can run at a time. Live audio goes directly to OpenAI. Codex manages chat history. Agent saves no call audio or transcripts.

Enable result and approval notifications in Settings on each device. On iPhone or iPad, open Agent from the Home Screen first.

Open the keyboard and tap **+** to attach a photo, video, recording or document. The mic dictates through ChatGPT with your Codex login. The square reviews a dictation and the arrow sends it. Codex accepts one attachment per message, up to 24 MB for audio or video and 6 MB otherwise.

Tap a video attachment or local video link to play it inline. File links can point into Downloads, Desktop, the conversation’s project or Codex’s generated images folder. Use **Open on Mac** in the local browser, or download and share on supported devices. Playback links expire after an hour. Reopen the file to renew one.

Start a fresh chat with a configured provider and project. Send `chat mobile` to open a blank chat, or `claude mobile fix login` to send only “fix login” as the first message. For a separate provider account, use `chat-work mobile`. Other messages stay in the current chat, even when they mention a project or include a command as an example. With no current chat, Agent uses the configured defaults. Restart Agent after editing `~/.agent/config.json`.

```json
{
  "commands": { "chat": "codex", "claude": "claude" },
  "defaultCommand": "chat",
  "defaultProject": "personal",
  "projects": { "personal": "~/Projects/personal", "mobile": "~/Projects/mobile" },
  "instances": { "work": { "codex": "~/.codex-work" } }
}
```

Agent reads local Codex and Claude Code histories across desktop, terminal and Agent. Paired devices can see those conversations and reply in the original working folder. Cloud-only chats are outside the local histories.

Installation copies missing Agent Remote settings, device credentials and drafts.

For an isolated local demo, run `agent mock`, open the printed controls URL and choose **Open Agent**. The isolated Codex app server sends requests to the mock on your computer. Stop it with Ctrl+C.
