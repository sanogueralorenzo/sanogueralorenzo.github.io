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

After installing a new build, restart the host. Tabs reload as soon as they reconnect and detect a web update. This interrupts calls and recordings and discards unsaved edits and drafts in other chats. The visible draft is restored.

For a phone, connect both devices to the same tailnet with MagicDNS and HTTPS enabled. Stop the local host, run `agent start --tailscale`, then `agent pair --tailscale`. Open the link in your phone browser. For an installed web app, add the site to your home screen and paste a fresh link inside it.

Chats open on the latest three exchanges. Scroll up to load earlier messages. Tap the microphone to dictate. Typing or attaching a file replaces the microphone with **Send**. To call Codex, choose **Call** in the four-square menu beside the message box. Speak over a reply to interrupt it. Use the image button to preview and send a photo to the call’s chat. The mic mutes while you pick a photo and returns to its previous state. Mute the speaker to read replies in the current chat view while keeping the mic on. Hang up with the red button or Escape. Switching chats or leaving the page ends the call.

Open the four-square menu and tap the chat title to switch chats. On desktop, press Cmd/Ctrl+K to open **Chats** directly, then use the arrow keys and Enter to select a result. Start typing to focus the message box. Choose **New chat** to pick a project, then a provider if you have more than one. Choose **Settings → Latest chat** to return to the latest chat. Switching chats keeps drafts separate in this tab. Only the visible draft is saved for reload.

Tap the model beside the title in the four-square menu to see the project, full model name and reasoning effort. Codex saves changes for subsequent turns in that chat. Claude details are read-only. Agent automatically names new Codex chats from the first message, goal or voice transcript.

**Chats** shows pins first, then up to three recent or unread chats per project. Tap a folder for its full history or **+** to start a chat there. **Other folders** groups chats outside configured projects. Search covers all chats and projects. Use **Settings → Pin conversation** to pin a chat.

Background replies leave your current chat open. A dot on the composer menu marks unread replies. Opening a chat marks it read in Codex. Claude indicators last only in the current tab.

Tap a long prompt to expand its three-line preview. The activity indicator opens work in other chats. Each progress update replaces the previous one until the final reply arrives. Tap the update or reply to see the updates for that turn. Use **Stop** at the bottom right of the progress message to interrupt the turn, even while drafting a follow-up.

Type `/goal` followed by an objective to set a goal. The goal appears above queued messages. Tap its text to edit, use the pause or resume button, or tap **×** and confirm to remove it. Completed goals remain available through `/goal`.

Tap a queued message to edit it in the composer. **✓** saves the edit and **×** cancels it. Both bring back your draft and attachment. Outside edit mode, the gold arrow steers the running Codex task and **×** dismisses the message.

Pins use Codex’s Pinned section and Claude Code’s `pinned` session tag. Agent leaves other sections and tags untouched. The installer adds the Claude Agent SDK for local tag changes.

Run `agent voice` to talk in the latest Codex chat in the current folder, or start a new one if there is none. Use `agent voice <thread-id>` to choose a chat. Press Ctrl+C to hang up. CLI audio requires macOS 14+ with Xcode Command Line Tools or Linux with `pacat` (PulseAudio or PipeWire).

Calls use the experimental Codex WebRTC protocol and require ChatGPT sign-in. Only one Agent call can run at a time. Live audio goes directly to OpenAI. Codex manages chat history. Agent saves no call audio or transcripts.

Enable result and approval notifications in Settings on each device. On iPhone or iPad, open Agent from the Home Screen first.

Choose **Attach** in the four-square menu to add a photo, video, file or audio recording. On desktop you can also drag a file into the conversation. The mic dictates through ChatGPT with your Codex login. Tap the arrow to send or **×** to cancel. Codex accepts one attachment per message, up to 24 MB for audio or video and 6 MB otherwise.

Replies support Markdown headings, emphasis, strikethrough, lists, read-only checklists, quotes, tables, links, images and code. Each code block has **Copy**, even when the language has no syntax highlighting. Raw HTML appears as text.

Photos, GIFs, video and audio appear in messages. Tap an image to enlarge it or tap again to close. Remote media loads only when you choose **Load Image**, **Load Video** or **Load Audio**. Playback depends on browser codecs.

Local file links can point into Downloads, Desktop, the conversation’s project or Codex’s generated images folder. For documents, use **Open on Mac** in the local browser, or download and share on supported devices. Local links expire after an hour. Reload the chat to renew them.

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
