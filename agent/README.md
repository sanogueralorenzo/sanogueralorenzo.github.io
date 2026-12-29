# Agent

Chat with your local Codex or Claude Code CLI in a desktop or mobile browser. Agent Bridge stays independent.

## Setup

On macOS or Linux, install stable Rust, OpenSSL development files, pkg-config, Node.js 22+ with npm, and a signed-in Codex CLI. From this directory run the following with `~/.local/bin` on your PATH.

```sh
./install.sh
codex app-server daemon start
agent start
agent pair
```

Open the single-use link within five minutes. Paired devices can read local Codex and Claude Code histories and use your CLI permissions in the original working folders. Run `agent pair revoke` to disconnect all devices. Installation copies missing settings, device credentials and drafts from Agent Remote.

Start Agent manually after each reboot. Use `agent status` and `agent stop` to manage the host. Restart after installing a build. Tabs reload when they reconnect and detect a web update. Only the visible draft survives a reload. Calls, recordings and unsaved edits are interrupted.

## Phone access

Connect both devices to the same tailnet with MagicDNS and HTTPS enabled. Stop the local host, run `agent start --tailscale`, then `agent pair --tailscale`. Open the link on your phone. For the installed web app, add the site to your home screen and paste a fresh link inside it.

With `--tailscale`, Agent stays available at http://127.0.0.1:4188/ while Tailscale is offline and retries phone access until you run `agent stop`. Plain `agent start` runs locally only.

Enable result and approval notifications in **Settings** on each device. On iPhone or iPad, open Agent from the Home Screen first.

## Projects and providers

Edit `~/.agent/config.json` and restart Agent. Sign in to each CLI account you configure.

```json
{
  "commands": { "chat": "codex", "claude": "claude" },
  "defaultCommand": "chat",
  "defaultProject": "personal",
  "projects": { "personal": "~/Projects/personal", "mobile": "~/Projects/mobile" },
  "instances": { "work": { "codex": "~/.codex-work" } }
}
```

Send `chat mobile` to open a blank chat, `claude mobile fix login` to start with “fix login”, or `chat-work mobile` to use the work account. Other messages go to the displayed reply destination. With no current chat, Agent uses the configured defaults.

## Chat

- **All chats** shows one card per chat. Cards group the provider icon and project in one chip beside the title. Compact cards show up to two lines of the latest reply. A spinner marks ongoing work and a dot marks unread replies.
- Select a card to mark it read and see the latest exchange. Tap its title for full history or your message bubble for the full request and attachments. **Close** returns to your draft.
- The blue border and empty composer show the reply destination. Scrolling, sending and incoming replies keep it selected. Swipe right on a compact card to focus the composer. Enter sends and Shift+Enter starts a new line.
- Type a project name for recent chats or `@title` to search. Tap a suggestion or use the arrow keys and Enter to select a chat.
- Tap **Chats** for recent conversations, drafts and call controls. Use **Search** or Cmd/Ctrl+K to search. Tap the model to change Codex settings for that chat. Claude details are read-only.
- With an empty input, tap **New chat** to reuse the current project and provider. Tap the project on the blank screen to change either or the back arrow to return to All chats. Unconfigured folders open the project picker.
- Use **Settings** to pin a chat. Pins use Codex’s Pinned section and Claude Code’s `pinned` session tag.
- Expand **Working** for earlier updates or **Worked for** after the reply arrives. **Stop** sits beside the spinner on both compact and selected cards. It interrupts that chat without switching the reply destination. Tap a queued message to edit it, use the arrow to steer, or **×** to dismiss.
- Send `/goal` followed by an objective. The footer below the reply shows the goal first, then queued follow-ups. Use `/goal` alone to check its status.
- **Attach** accepts one file per Codex message, up to 24 MB for audio or video and 6 MB otherwise. The selected card shows images, GIFs, video and audio from the latest turn. Remote media loads on request. Reload the chat to renew local file links after an hour.

## Voice

Tap the microphone to dictate or choose **Call** in **Chats**. Calls use experimental Codex WebRTC with ChatGPT sign-in. Only one call can run at a time. Live audio goes directly to OpenAI. Codex manages history. Agent saves no call audio or transcripts.

Run `agent voice` for the latest Codex chat in the current folder or `agent voice <thread-id>` for a specific chat. Press Ctrl+C to hang up. CLI audio requires macOS 14+ with Xcode Command Line Tools or Linux with `pacat` (PulseAudio or PipeWire).

## Local demo

Run `agent mock`, open the printed controls URL and choose **Open Agent**. The isolated Codex app server sends requests to the mock on your computer. Stop it with Ctrl+C.
