# Plugins

Agent Web builds a local catalog in `~/.local/lib/agent/plugins`. New installations start with no plugins enabled. Install either feature independently, or both. Changes apply to running Web and voice sessions. Only install trusted executables. Plugins run with your user permissions.

```sh
agent plugin install next-turn
agent plugin install thread-naming
agent plugin list
agent plugin remove next-turn
agent plugin reload
```

Install registers an executable’s hooks in `~/.agent/plugins.json`. Remove unregisters it and keeps the catalog copy. Reload reads the installed plugins’ hooks again. Each event starts a separate process that exchanges newline-delimited JSON over stdin and stdout. Canceling a request stops its process.

## Adding a plugin

Create a Rust binary crate under this folder with a matching lowercase, hyphenated name and a Cargo.lock. Use [the SDK](sdk/src/lib.rs) and call `run` with your hooks and handler. From this directory, run `./build.sh my-plugin`, then `agent plugin install my-plugin`. After rebuilding an installed plugin, run `agent plugin reload`.

- [Thread Naming](thread-naming) handles `ThreadCreated` and returns a name if the thread is unnamed.
- [Next Turn](next-turn) handles `ComposerSuggestion` for idle, completed turns. The composer shows the first available suggestion in plugin name order.
