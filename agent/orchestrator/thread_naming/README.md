# Thread Naming

[Thread Naming](src/lib.rs) drafts a title from the first accepted message, goal objective or nonempty user transcript in a new Codex chat. It uses GPT-5.6 Luna at low effort when available through ChatGPT, otherwise the configured default. A background request generates one line of up to 36 characters. The feature checks the saved name before writing so a manual rename takes precedence.

Engine reports first input and handles Codex model discovery, isolated generation and thread name reads and writes. Web registers the feature for its server and standalone voice command. Claude and explicit bridge titles follow their own paths.

## Removing Thread Naming

Delete `agent/orchestrator/thread_naming`. In `agent/bridges/web`, remove the three lines found by `rg 'agent[-_]thread[-_]naming' Cargo.toml src` and run `cargo build` to refresh the lockfile. Remove the feature link from Agent’s README. Engine and Next Turn build independently.
