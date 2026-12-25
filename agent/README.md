# Agent

Ask for work in one conversation. Agent finds the relevant context, delegates to workers, runs independent requests together and waits for prerequisites. Reply to a specific answer, steer a request in progress or stop and continue it without interrupting other work.

## Host

Use macOS or Linux with Node.js 26+, npm and JDK 21. Sign in to an installed CLI with `codex login`, `claude auth login` or `agy acp --login`. Keep the checkout in place and add `~/.local/bin` to your PATH.

```sh
cd agent
./install.sh
agent start
agent pair
```

Open the single-use link in a browser on the host or paste it into the desktop app within five minutes. Run `agent` in a terminal for keyboard access. Tab selects a request and Escape returns to the composer. For an SSH tunnel, forward local port 4188 to 127.0.0.1:4188 on the host.

For phones, connect both devices to Tailscale, install OpenSSL 3+ on the host, start with `agent start --tailscale` and paste an `agent pair --tailscale` link into a native client. Use `agent pair revoke` to disconnect all devices. Only pair trusted devices. They can see the conversation and request work with your host account's permissions.

Use `agent status` and `agent stop` to manage the host. Run the installer again to update. It migrates existing device credentials, drafts, project shortcuts and installed integrations. Backups and durable work live in `~/.agent`. Provider histories stay with their CLIs. The optional `workspace` and `projects` fields in `~/.agent/config.json` set the default directory and map project names to paths.

## Clients

From `agent/client`, run `./gradlew :shared:run` for desktop or `./gradlew :shared:packageDistributionForCurrentOS` for a package. Use `./gradlew :android:installOptimized` with Android SDK 37.1. For iOS, run `cd ios && xcodegen generate && open AgentRemote.xcodeproj` on macOS.

Dictation requires Codex signed in with ChatGPT. Attach one file per message, up to 6 MB for documents and images or 24 MB for audio and video. Uploaded files expire after about a day. Native computer control requires Codex Computer Use on macOS and asks for approval in Agent.

[Voice](voice/README.md) · [Slack and GitHub](integrations/README.md)

## Offline checks

Run `agent mock` to open a temporary host with a simulated provider. Open its printed link and try `delegate check the build`, `slow example` or `approval`. Set HOME to the printed workspace when running `agent terminal` or `agent pair` for another client. Ctrl+C removes the workspace.
