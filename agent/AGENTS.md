# Agent

- Follow the repository’s `AGENTS.md`.
- Keep provider integrations, configuration, sessions and execution in Engine.
- Keep interfaces, routing and delivery in their respective bridges.
- Bridges depend only on Engine, never on other bridges.
- Each bridge must be independently installable and configurable.
- Keep bridge-specific dependencies and credentials inside each bridge.
- Share behavior through Engine. Avoid duplicating provider logic.
- Reserve cross-session coordination for Orchestrator.
- Never let unsent drafts block updates, testing, or session switching.
- Verify affected bridges in isolation.
