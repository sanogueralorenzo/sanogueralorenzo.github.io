# Voice

Dictate into a text field, shorten a message or delegate a task to [Agent CLI](../agent/bridges/cli). Dictation and Shorten work independently of Agent.

- [Android](android/) uses your keyboard mic or records a task directly in Voice. Delegation requires a paired host.
- [Mac](mac/) uses Fn to dictate, Fn + Control to shorten and Fn + Option to delegate through a local CLI.

Both apps send recordings to OpenAI. Delegate sends the original transcript to Agent and opens a new session.

## Shared libraries

- [Web](web/) exports `record`, `waveform` and `clock` from `index.ts`. The caller owns the controls and the abort signal.
- [Core](core/) exposes Rust `transcribe` with a token callback and optional rewriting, plus `shorten` for text alone. Build with `cargo build --locked --manifest-path voice/core/Cargo.toml` from the repository root.

[Agent Web UI](../agent/bridges/web) uses both libraries. Neither requires a Voice app.
