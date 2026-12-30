# Agent Web UI

Chat with your local Codex or Claude Code CLI in a desktop or mobile browser. The Web UI includes voice and runs independently of Extensions.

## Setup

On macOS or Linux, install stable Rust, OpenSSL development files, pkg-config, Node.js 22+ with npm, and a signed-in Codex CLI. Create [`~/.agent/config.json`](#projects-and-providers) before starting Agent. Add `~/.local/bin` to your PATH. To download just the Web UI and Engine, run

```sh
git clone --depth 1 --filter=blob:none --sparse https://github.com/sanogueralorenzo/sanogueralorenzo.github.io.git agent-web
git -C agent-web sparse-checkout set agent/engine agent/bridges/web
cd agent-web/agent/bridges/web
```

From `agent/bridges/web`, run

```sh
./install.sh
codex app-server daemon start
agent start
agent pair
```

Open the single-use link within five minutes. Paired devices can read local Codex and Claude Code histories and use your CLI permissions in the original working folders. Run `agent pair revoke` to disconnect all devices.

Start Agent manually after each reboot. Use `agent status` and `agent stop` to manage the host. Restart after installing a build. Tabs reload when they reconnect and detect a web update. Only the visible draft survives a reload. Calls, recordings and unsaved edits are interrupted.

## Phone access

Connect both devices to the same tailnet with MagicDNS and HTTPS enabled. Stop the local host, run `agent start --tailscale`, then `agent pair --tailscale`. Open the link on your phone. For the installed web app, add the site to your home screen and paste a fresh link inside it.

With `--tailscale`, Agent stays available at http://127.0.0.1:4188/ while Tailscale is offline and retries phone access until you run `agent stop`. Plain `agent start` runs locally only.

Enable result and approval notifications in **Settings** on each device. On iPhone or iPad, open Agent from the Home Screen first.

## Projects and providers

Agent requires both defaults in `~/.agent/config.json`. Set `defaultCommand` to a key in `commands` and `defaultProject` to a key in `projects`. A project's path sets the working directory. Each command's `home` selects the CLI account directory. Restart Agent after edits.

```json
{
  "commands": {
    "chat": { "provider": "codex", "home": "~/.codex" },
    "claude": { "provider": "claude", "home": "~/.claude" },
    "work": { "provider": "codex", "home": "~/.codex-work" },
    "claude-work": { "provider": "claude", "home": "~/.claude-work" }
  },
  "defaultCommand": "chat",
  "defaultProject": "personal",
  "projects": { "personal": "~/Projects/personal", "mobile": "~/Projects/mobile", "home": "~/" }
}
```

In the main composer, type or dictate a project (`mobile`, `home`), a command (`chat`, `work`), or both in either order. Agent fills in the missing default. Send the shortcut alone to open a draft or add instructions to start a new chat. “Work mobile, fix login!” sends only “fix login!” to Codex Work in mobile. Card dictation and explicitly chosen new chats keep their destination.

## Chat

- Scroll up in the feed to load older chats ten at a time. Only selecting a chat marks it read.
- Follow a Codex or Claude session link in a reply to select that chat in Agent. Your draft stays with the original chat.
- Select a card to reply. Its outline marks the destination. With an empty composer, use ↑ and ↓ to select adjacent cards. Tap the selected title for read-only history. Scroll up to load earlier exchanges. Choose **Back to conversation** or press Escape to return to your draft.
- Swipe left on a finished chat or select it and use the top-right archive button. Archiving the selected chat selects the last remaining card. Undo within five seconds to restore it, or use **Chats → Archived chats** later.
- Choose **Search** in the four-square menu or press Cmd/Ctrl+K to find chats. Choose **Switch** to see recent chats or change project and provider. The destination row above the composer offers the same controls and hides while the selected card is in view. Type `@title` to search.
- **New chat** uses **Settings → New chat defaults** and keeps the feed visible. The conversation starts with your first message.
- Send while Agent is working to queue a follow-up. Tap it to edit, use the arrow to steer, or **×** to remove it. The square stops the current turn.
- Send `/goal` with an objective to set a goal or alone to check its status.
- Attach one file per Codex message, up to 24 MB for audio or video and 6 MB otherwise. Remote media loads on request.

## Voice

Swipe right on a card or hover over another card and click its microphone to select it and dictate. Only the dictation is sent. Your draft and attachment stay in the composer.

Choose **Call** in the four-square menu for live voice. Calls use experimental Codex WebRTC with ChatGPT sign-in. Only one call can run at a time. Live audio goes directly to OpenAI. Codex manages history. Agent saves no call audio or transcripts.

Run `agent voice` for the latest Codex chat in the current folder or `agent voice <thread-id>` for a specific chat. Press Ctrl+C to hang up. CLI audio requires macOS 14+ with Xcode Command Line Tools or Linux with `pacat` (PulseAudio or PipeWire).

## Local demo

Run `agent mock`, open the printed controls URL and choose **Open Agent**. The isolated Codex app server sends requests to the mock on your computer. Stop it with Ctrl+C.
