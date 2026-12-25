# Headless setup

On a headless Linux host with Node 26+, install Agent and at least one official CLI. Sign in under the same OS account that runs Agent:

- Codex: `codex login --device-auth`
- Claude Code: `claude auth login`
- Google Antigravity: `agy acp --login`

Follow the [Agent setup](../README.md) on the host, then run `agent start`.

To use the UI from your laptop, forward its port and open `http://127.0.0.1:4181`:

```bash
ssh -N -L 4181:127.0.0.1:4180 user@pi-host
```

Use `agent status` to check Agent and `agent stop` to shut it down. Start Agent manually after reboot.

Native Computer Use requires macOS. Coding and shell tools run on the Agent host.
