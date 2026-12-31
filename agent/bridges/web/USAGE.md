# Using Agent Web UI

[Setup and configuration](README.md)

## Shortcuts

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

**Settings → Transcription history** can keep up to 50 transcripts in memory. History starts off. Refreshing or closing the tab clears history, drafts and attachments. Pairing and the history preference survive a refresh.

Tap the microphone to dictate. The arrow sends the transcript. **Shorten and review** prepares a shorter draft for review. If rewriting fails, you get the original transcript.

Swipe right on a card or hover over another card and click its microphone to select it and dictate. Only the dictation is sent. Your draft and attachment stay in the composer.

Choose **Call** in the four-square menu for live voice. Calls use experimental Codex WebRTC with ChatGPT sign-in. Only one call can run at a time. Live audio goes directly to OpenAI. Codex manages history. Agent saves no call audio or transcripts.

Run `agent voice` for the latest Codex chat in the current folder or `agent voice <thread-id>` for a specific chat. Press Ctrl+C to hang up. CLI audio requires macOS 14+ with Xcode Command Line Tools or Linux with `pacat` (PulseAudio or PipeWire).
