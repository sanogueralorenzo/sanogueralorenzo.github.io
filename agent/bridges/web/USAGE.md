# Using Agent Web UI

[Setup and configuration](README.md)

## Shortcuts

In the main composer, type or dictate a project (`mobile`, `home`), a command (`chat`, `work`), or both in either order. Agent fills in the missing default. Send the shortcut alone to open a draft or add instructions to start a new chat. “Work mobile, fix login!” sends only “fix login!” to Codex Work in mobile. Card dictation and explicitly chosen new chats keep their destination.

## Chat

- New requests and final replies move to the bottom. Progress and approval requests stay in place. Scroll up for older chats in batches of 16.
- Read and stopped chats show just the title when unselected. Unread replies show up to two lines. Approve or decline a request without switching chats.
- Follow a Codex or Claude session link in a reply to select that chat in Agent. Your draft stays with the original chat.
- Select a chat to read the full reply and mark it read. The provider and project appear below the selected title. With an empty composer, use ↑ and ↓ to switch chats. Tap a chat title to see the last two prompts and replies inline. Tap again for just the latest reply. While Agent works, the previous turn stays visible as a preview.
- Tap **Working** when the arrow appears to read progress updates without expanding or switching chats. Tap it again to hide them.
- Swipe left on a finished chat or select it and use the top-right archive button. Archiving the selected chat selects the last remaining card. Undo within five seconds to restore it, or use **Search → Archived chats** later.
- Tap the right chevron to slide actions over your draft. Tap the left chevron to go back. Your draft and attachments stay in place.
- Choose **Search** in the actions menu or press Cmd/Ctrl+K to find chats. When the selected card is offscreen, tap its name above the composer to scroll back to it. Type `@title` to search.
- The same menu has attachments, settings and **New chat**. A new chat uses **Settings → New chat defaults** and keeps the feed visible. Tap the new chat label above the composer to change the project or provider before sending.
- With Next Turn installed, Agent may suggest a follow-up using up to three turns from the selected chat. Tap it or press Tab in the composer to edit it before sending. Type or press Escape to dismiss it.
- Send while Agent is working to queue a follow-up. Tap it to edit, use the arrow to steer, or **×** to remove it. The square stops the current turn. Select a stopped chat and tap the play icon to resume.
- Send `/goal` with an objective to set a goal or alone to check its status.
- Attach files to a Codex message up to 24 MB total. Each file other than audio or video can be up to 6 MB. Remote media loads on request.
- Self-contained HTML visualizations appear in replies. Tap the title to expand one and **×** to return. Previews run in a sandbox that blocks external scripts and network requests.

## Voice

Tap the microphone and speak when four bars appear. Tap the bars to send, hold to shorten and send, or tap **×** to cancel and keep your draft. At ten minutes, recording ends and sends automatically without shortening.

Add text or files before or during recording. Shortening sends only the transcript to OpenAI for rewriting. Shrinking lines indicate shortening. If it fails, Agent sends the original transcript. Your typed text and attachments follow unchanged. Swipe right on a card or click its microphone to dictate with that chat’s draft.

Choose **Call** in the actions menu for live voice. Calls use experimental Codex WebRTC with ChatGPT sign-in. Only one call can run at a time. Live audio goes directly to OpenAI. Codex manages history. Agent saves no call audio or transcripts.

Run `agent voice` for the latest Codex chat in the current folder or `agent voice <thread-id>` for a specific chat. Press Ctrl+C to hang up. CLI audio requires macOS 14+ with Xcode Command Line Tools or Linux with `pacat` (PulseAudio or PipeWire).
