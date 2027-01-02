# Agent Web UI

Chat with your local Codex or Claude Code CLI in a desktop or mobile browser. The Web UI includes voice and runs independently of Extensions.

## Setup

On macOS or Linux, install stable Rust, OpenSSL development files, pkg-config, Node.js 22+ with npm, and a signed-in CLI for each configured provider. Create [`~/.agent/config.json`](#projects-and-providers) before starting Agent. Add `~/.local/bin` to your PATH. To download Web UI, Engine, Plugins and the two shared Voice libraries, run

```sh
git clone --depth 1 --filter=blob:none --sparse https://github.com/sanogueralorenzo/sanogueralorenzo.github.io.git agent-web
git -C agent-web sparse-checkout set agent/engine agent/plugins agent/bridges/web voice/core voice/web
cd agent-web/agent/bridges/web
```

From `agent/bridges/web`, run the following. Skip the daemon command for a Claude-only setup.

```sh
./install.sh
codex app-server daemon start
agent start
agent pair
```

The installer builds the local [plugin catalog](../../plugins). Enable only the features you want with `agent plugin install next-turn` or `agent plugin install thread-naming`. Plugin changes take effect without restarting Agent.

Open the single-use link within five minutes. Paired devices can read local Codex and Claude Code histories and use your CLI permissions in the original working folders. Run `agent pair revoke` to disconnect all devices.

Start Agent manually after each reboot. Use `agent status` and `agent stop` to manage the host. Restart after installing a build. Reloading clears drafts and attachments and interrupts calls and recordings.

## Phone access

Connect both devices to the same tailnet with MagicDNS and HTTPS enabled. Stop the local host, run `agent start --tailscale`, then `agent pair --tailscale`. Open the link on your phone. For the installed web app, add the site to your home screen and paste a fresh link inside it.

With `--tailscale`, Agent stays available at http://127.0.0.1:4188/ while Tailscale is offline and retries phone access until you run `agent stop`. Plain `agent start` runs locally only.

Allow notifications when the browser asks after pairing to receive approvals and results. On iPhone or iPad, open Agent from the Home Screen first.

## Projects and providers

In `~/.agent/config.json`, set `defaultCommand` to a key in `commands` and `defaultProject` to a key in `projects`. A project's path sets the working directory. Only declared providers appear. Each command’s `home` selects the CLI account directory. Restart Agent after edits.

```json
{
  "commands": {
    "chat": { "provider": "codex", "home": "~/.codex" },
    "claude": { "provider": "claude", "home": "~/.claude" },
    "work": { "provider": "codex", "home": "~/.codex-work" },
    "claude-work": { "provider": "claude", "home": "~/.claude-work" }
  },
  "defaultCommand": "chat",
  "defaultVoice": "chat",
  "defaultProject": "personal",
  "projects": { "personal": "~/Projects/personal", "mobile": "~/Projects/mobile", "home": "~/" }
}
```

Start one daemon per configured Codex home, for example `CODEX_HOME="$HOME/.codex-work" codex app-server daemon start`.

Dictation and shortening use the chat’s Codex account or the provider selected for a new chat. Sign in with ChatGPT. To use one account everywhere, including Claude chats, set `defaultVoice` to a Codex command as shown above. Live calls always use the conversation’s account.

Try `work mobile fix login` to send “fix login” to Codex Work in the mobile folder. See [shortcuts, chat and voice](USAGE.md) for more.

## Local demo

Run `agent mock`, open the printed controls URL and choose **Open Agent**. The isolated Codex app server sends requests to the mock on your computer. Stop it with Ctrl+C.
