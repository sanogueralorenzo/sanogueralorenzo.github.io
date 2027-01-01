# Voice

Dictate or shorten text in the focused field on [Mac](mac) or [Android](android). Both apps work independently of Agent, pairing and Tailscale. They require a ChatGPT sign-in and internet access. Neither keeps a transcript history.

- [Core](core) transcribes audio through OpenAI and optionally shortens the text. If shortening fails, it returns the original transcript.
- [Native](native) exposes Core to Kotlin and Swift through a shared Rust runtime and C interface. Each app supplies its own account and handles recording and text insertion.
- [Web](web) provides browser recording, waveform and timer controls for [Agent Web](../agent/bridges/web).

Build with `cargo build --locked --manifest-path voice/native/Cargo.toml` from the repository root.
