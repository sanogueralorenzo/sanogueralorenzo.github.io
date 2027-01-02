# Thread Naming

[Thread Naming](src/lib.rs) drafts a title from the first accepted message, goal objective or nonempty user transcript in a new Codex chat. It uses GPT-5.6 Luna at low effort when available through ChatGPT, otherwise the configured default. A background request generates one line of up to 36 characters. The feature checks the saved name before writing so a manual rename takes precedence.

Web subscribes once in `src/main.rs` for both the server and standalone voice command. Engine emits `ThreadCreated` with the Codex thread and its first accepted input. A new voice call waits for the first nonempty user transcript. Resuming a chat and retrying a delivery do not emit another event.

## Removing Thread Naming

Delete `agent/orchestrator/thread_naming`. In `agent/bridges/web`, set `ON_THREAD_CREATED` to `None` in `src/main.rs`, remove `agent-thread-naming` from `Cargo.toml` and run `cargo build` to refresh the lockfile. Remove the feature link from Agent’s README. Engine and Next Turn build independently.
