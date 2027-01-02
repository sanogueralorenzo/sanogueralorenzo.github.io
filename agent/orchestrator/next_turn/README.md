# Next Turn

[NextTurn](src/lib.rs) decides when to offer an editable follow-up and shares one prediction per conversation and turn. Engine supplies recent exchanges and isolated provider calls. Codex automatic titles use the same generation code independently.

[Agent Web](../../bridges/web/next_turn) owns the authenticated suggestion handler, composer hint and styles. Web passes eligibility through `activity.suggest` and requests a draft through the `suggestion` action. Only the user can send it.

## Removing Next Turn

1. Remove `agent/orchestrator/next_turn` and `agent/bridges/web/next_turn`.
2. From `agent/bridges/web`, find the dependency, server and client registrations with the command below. Remove those lines and change `(row, thread)` to `(_, thread)` in the `Activity` mapping in `src/server/feed/updates.rs`.
3. Run `npm --prefix client run build` and `cargo build` to rebuild Web and refresh its lockfile. Remove the Next Turn references in Agent’s README and Web’s usage guide.

```sh
rg -ni 'next[_-]?turn|\bsuggestion\b|\bsuggest:' Cargo.toml src client -g '!**/node_modules/**' -g '!**/dist/**'
```
