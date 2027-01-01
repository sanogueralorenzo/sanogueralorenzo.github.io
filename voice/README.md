# Voice

Dictate or shorten text in the focused field on [Mac](mac) or [Android](android). Both apps work independently of Agent, pairing and Tailscale. They require a ChatGPT sign-in and internet access. Neither keeps a transcript history.

- [Core](core) transcribes audio through OpenAI and optionally shortens the text. If shortening fails, it returns the original transcript. Mac and Android enable the `native` feature for the Rust runtime and [C interface](core/voice.h). Each app handles sign-in, recording and text insertion.
- [Web](web) provides browser recording, waveform and timer controls for [Agent Web](../agent/bridges/web).

Build Core from the repository root with `cargo build --locked --manifest-path voice/core/Cargo.toml`. Add `--features native` to include the C bindings.
