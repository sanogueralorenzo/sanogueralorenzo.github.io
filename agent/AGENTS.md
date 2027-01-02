# Agent

- Keep provider logic, configuration, sessions and execution in Engine.
- Each bridge owns its interface, routing, delivery, dependencies and credentials.
- Use Engine for shared Agent behavior. Never depend on another bridge.
- Keep each bridge independently installable and configurable.
- Verify affected bridges in isolation.
- After changes that affect Agent Web, rebuild, install, restart with the current network settings, and verify the live site.
