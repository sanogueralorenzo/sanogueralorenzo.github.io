"""Configure and validate Agent settings."""

import json
import shutil
import subprocess
from pathlib import Path


def validate(home, binary):
    result = subprocess.run(
        [str(binary), "config", "--home", str(home)], capture_output=True, text=True
    )
    if result.returncode:
        raise ValueError(
            result.stderr.strip().removeprefix("Agent: ")
            or "Invalid configuration. Edit config.json and run agent integrations setup."
        )
    return json.loads(result.stdout)


def save(path, config):
    path.parent.mkdir(parents=True, exist_ok=True, mode=0o700)
    if path.exists():
        if config == json.loads(path.read_text()):
            return
        backup = path.with_suffix(".previous")
        if not backup.exists():
            shutil.copyfile(path, backup)
            backup.chmod(0o600)
    staged = path.with_suffix(".tmp")
    staged.write_text(json.dumps(config, indent=2) + "\n")
    staged.chmod(0o600)
    staged.replace(path)


def configure(home, checkout, workspace, binary):
    path = home / "config.json"
    slack = home / "integrations/slack/config.json"
    settings = json.loads(slack.read_text()) if slack.exists() else {}
    commands = settings.pop("commands", {})
    if path.exists():
        commands = json.loads(path.read_text())["commands"]
    node = shutil.which("node")
    if not node:
        raise ValueError("Install Node.js 26 or newer.")

    def adapter(provider):
        args = [node, str(checkout / "request.ts"), provider]
        return {"start": args, "resume": [*args, "{session_id}"]}

    for key, command in commands.items():
        args = command["start"]
        if len(args) == 2 and Path(args[1]).name in ("codex.py", "claude.py") and Path(args[1]).parent.name == "agents":
            commands[key] = adapter("auto" if key.lower() == "chat" else Path(args[1]).stem)
        elif len(args) == 3 and Path(args[1]).name == "request.ts":
            commands[key] = adapter(args[2])
    save(path, {"commands": commands or {"chat": adapter("auto"), "claude": adapter("claude")}})
    if slack.exists():
        save(slack, settings)
    elif not (home / "integrations/github/config.json").exists():
        save(slack, {"workspace": str(workspace.expanduser().resolve()), "projects": {}})
    return validate(home, binary)["keywords"]


def report_status(home, integrations):
    binary = home / "bin/agent-bridge"
    if not binary.is_file():
        raise ValueError("Rust bridge is missing. Run agent integrations setup.")
    path = home / "config.json"
    if not path.is_file():
        raise ValueError("Agent is not configured. Run agent integrations setup.")
    print(f"Configuration: {path}", flush=True)
    config = validate(home, binary)
    print("Keywords: " + " / ".join(config["keywords"]))
    slack = integrations.get("slack", {})
    if slack.get("error"):
        print("Last Slack request: " + slack["error"]["message"])
    github = integrations.get("github")
    if github:
        print(f"GitHub: {github['pending']} queued or running, {github['replies']} replies")
        if github.get("error"):
            print("Last GitHub request: " + github["error"])
