# Agent

- Keep provider logic, configuration, sessions and execution in Engine.
- Isolate optional features in Orchestrator so Engine never depends on them.
- Each bridge owns its interface, routing, delivery, dependencies and credentials.
- Use Engine for shared Agent behavior. Never depend on another bridge.
- Keep each bridge independently installable and configurable.
- Verify affected bridges in isolation.
- After Agent Web changes, reinstall, restart and verify the live site.
