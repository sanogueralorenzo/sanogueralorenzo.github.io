# Agent

- Keep provider behavior, account resolution and session lifecycle in `engine/`. Build it independently with `cargo build --locked` from that directory.
- Keep browser assets, pairing, Tailscale, dictation and live voice in `bridges/web/`. Run `npm --prefix web run build` before building the host there.
- Keep Slack and GitHub routing, worktrees, reply delivery and popup controls in `bridges/extensions/`. Build with `cargo build --locked --manifest-path bridge/Cargo.toml` there.
- Each bridge must install with only its directory and Engine. Keep bridge-specific dependencies, credentials and configuration local to that bridge. Check each affected install in isolation.
- Put future clients under `bridges/`. Reserve cross-session coordination for a future Orchestrator.
