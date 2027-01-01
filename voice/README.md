# Voice

Shared dictation for [Agent on Android](../agent/bridges/android), [Mac](../agent/bridges/mac) and [Web](../agent/bridges/web). Standalone dictation and shortening on Mac and Android work without a session host.

- [Core](core) transcribes audio through OpenAI and optionally shortens the text. If shortening fails, it returns the original transcript.
- [Native](native) exposes Core to Kotlin and Swift through a static Rust library and C interface. Each app supplies its own account and handles recording and text insertion.
- [Web](web) provides browser recording, waveform and timer controls.

Build with `cargo build --locked --manifest-path voice/native/Cargo.toml` from the repository root.
