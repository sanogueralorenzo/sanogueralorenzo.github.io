# Thread Naming

Run `agent plugin install thread-naming` to name new Codex chats from the first accepted message, goal objective or nonempty user transcript. Resuming or retrying a chat does not trigger naming.

The plugin requests GPT-6 Luna with reasoning disabled when available through ChatGPT, otherwise the configured default. Agent checks for an existing name before saving the title.
