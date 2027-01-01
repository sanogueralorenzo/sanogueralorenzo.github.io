# Using Agent Web UI

[Setup and configuration](README.md)

## Shortcuts

In the main composer, type or dictate a project (`mobile`, `home`), a command (`chat`, `work`), or both in either order. Agent fills in the missing default. Send the shortcut alone to open a draft or add instructions to start a new chat. “Work mobile, fix login!” sends only “fix login!” to Codex Work in mobile. Card dictation and explicitly chosen new chats keep their destination.

## Chat

- New requests and final replies move to the bottom. Progress and approval requests stay in place. Scroll up for older chats in batches of 16.
- Read and stopped chats show just the title when unselected. Unread replies show up to two lines. Approve or decline a request without switching chats.
- Follow a Codex or Claude session link in a reply to select that chat in Agent. Your draft stays with the original chat.
- Select a chat to read the full reply and mark it read. The blue row is your reply destination. With an empty composer, use ↑ and ↓ to switch chats. Tap the selected chat’s title or history icon for prompts, earlier turns and progress details.
- Swipe left on a finished chat or select it and use the top-right archive button. Archiving the selected chat selects the last remaining card. Undo within five seconds to restore it, or use **Search → Archived chats** later.
- Choose **Search** in the four-square menu beside the message field or press Cmd/Ctrl+K to find chats. When the selected card is offscreen, tap its name above the composer to scroll back to it. Type `@title` to search.
- The same menu has attachments, settings and **New chat**. A new chat uses **Settings → New chat defaults** and keeps the feed visible. Tap the new chat label above the composer to change the project or provider before sending.
- Send while Agent is working to queue a follow-up. Tap it to edit, use the arrow to steer, or **×** to remove it. The square stops the current turn. Select a stopped chat and tap the play icon to resume.
- Send `/goal` with an objective to set a goal or alone to check its status.
- Attach one file per Codex message, up to 24 MB for audio or video and 6 MB otherwise. Remote media loads on request.

## Voice

Tap the microphone and speak when four bars appear. Tap the arrow to send the transcript or **×** to cancel. A chat bubble appears while sending. At two minutes, recording stops for review without sending.

Swipe right on a card or hover over another card and click its microphone to select it and dictate. Only the dictation is sent. Your draft and attachment stay in the composer.

Choose **Call** in the four-square menu for live voice. Calls use experimental Codex WebRTC with ChatGPT sign-in. Only one call can run at a time. Live audio goes directly to OpenAI. Codex manages history. Agent saves no call audio or transcripts.

Run `agent voice` for the latest Codex chat in the current folder or `agent voice <thread-id>` for a specific chat. Press Ctrl+C to hang up. CLI audio requires macOS 14+ with Xcode Command Line Tools or Linux with `pacat` (PulseAudio or PipeWire).
