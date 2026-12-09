"""Configure Slack providers and report integration status."""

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
            or "Invalid Slack configuration. Edit config.json and run agent-bridge setup."
        )
    return json.loads(result.stdout)["integrations"]["slack"]["keywords"]


def configure(home, checkout, workspace, binary):
    path = home / "integrations/slack/config.json"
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
        workspace = workspace.expanduser().resolve()
        if not workspace.is_dir():
            raise ValueError(
                "Choose an existing directory with --workspace /path/to/project."
            )
        path.parent.mkdir(parents=True, exist_ok=True, mode=0o700)
        with path.open("x") as file:
            json.dump(
                {
                    "workspace": str(workspace),
                    "projects": {},
                    "commands": commands,
                },
                file,
                indent=2,
            )
            file.write("\n")
        path.chmod(0o600)
    return validate(home, binary)


def report_status(home, slack):
    binary = home / "bin/agent-bridge"
    if not binary.is_file():
        raise ValueError("Rust bridge is missing. Run agent-bridge setup.")
    path = home / "integrations/slack/config.json"
    if not path.is_file():
        raise ValueError("Slack is not configured. Run agent-bridge setup.")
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
            print(
                name
                + ": "
                + (
                    "installed (login checked when a request runs)"
                    if shutil.which(name)
                    else "not found; install the CLI and run agent-bridge setup"
                )
            )
    if slack.get("error"):
        print("Last request: " + slack["error"]["message"])
