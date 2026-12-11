"""Configure and validate Agent Bridge settings."""

import json
from pathlib import Path
import shutil
import subprocess
import sys


def validate(home, binary):
    result = subprocess.run(
        [str(binary), "config", "--home", str(home)], capture_output=True, text=True
    )
    if result.returncode:
        raise ValueError(
            result.stderr.strip().removeprefix("Agent Bridge: ")
            or "Invalid configuration. Edit config.json and run agent-bridge setup."
        )
    return json.loads(result.stdout)["keywords"]


def create_config(path, settings):
    path.parent.mkdir(parents=True, exist_ok=True, mode=0o700)
    with path.open("x") as file:
        path.chmod(0o600)
        json.dump(settings, file, indent=2)
        file.write("\n")


def configure(home, checkout, workspace, binary):
    path = home / "config.json"
    if not path.exists():
        commands = {}
        for keyword, agent in [("chat", "codex"), ("claude", "claude")]:
            if shutil.which(agent):
                wrapper = str(checkout / "agents" / f"{agent}.py")
                commands[keyword] = {
                    "start": [sys.executable, wrapper],
                    "resume": [sys.executable, wrapper, "{session_id}"],
                }
        if not commands:
            raise ValueError(
                "Install and sign in to Codex or Claude first, then run agent-bridge setup."
            )
        create_config(path, {"commands": commands})
    slack = home / "integrations/slack/config.json"
    if not slack.exists() and not (home / "integrations/github/config.json").exists():
        workspace = workspace.expanduser().resolve()
        if not workspace.is_dir():
            raise ValueError(
                "Choose an existing directory with --workspace /path/to/project."
            )
        create_config(slack, {"workspace": str(workspace), "projects": {}})
    return validate(home, binary)


def report_status(home, integrations):
    binary = home / "bin/agent-bridge"
    if not binary.is_file():
        raise ValueError("Rust bridge is missing. Run agent-bridge setup.")
    path = home / "config.json"
    if not path.is_file():
        raise ValueError("Agent Bridge is not configured. Run agent-bridge setup.")
    print(f"Configuration: {path}", flush=True)
    keywords = validate(home, binary)
    print("Keywords: " + " / ".join(keywords))
    config = json.loads(path.read_text())
    for name in ["codex", "claude"]:
        if any(
            Path(arg).name == f"{name}.py"
            for entry in config["commands"].values()
            for arg in entry["start"]
        ):
            detail = (
                "installed (login checked when a request runs)"
                if shutil.which(name)
                else "not found. Install the CLI and run agent-bridge setup"
            )
            print(f"{name}: {detail}")
    slack = integrations.get("slack", {})
    if slack.get("error"):
        print("Last Slack request: " + slack["error"]["message"])
    github = integrations.get("github")
    if github:
        print(f"GitHub: {github['pending']} queued or running, {github['replies']} replies")
        if github.get("error"):
            print("Last GitHub request: " + github["error"])
