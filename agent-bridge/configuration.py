"""Configure and validate Agent Bridge settings."""

import json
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
    return json.loads(result.stdout)


def create_config(path, settings):
    path.parent.mkdir(parents=True, exist_ok=True, mode=0o700)
    with path.open("x") as file:
        path.chmod(0o600)
        json.dump(settings, file, indent=2)
        file.write("\n")


def adapter(checkout, agent):
    start = [sys.executable, str(checkout / "agents" / f"{agent}.py")]
    return {"start": start, "resume": [*start, "{session_id}"]}


def configure(home, checkout, binary):
    config = home / "config.json"
    if not config.exists():
        commands = {
            keyword: adapter(checkout, agent)
            for keyword, agent in (("chat", "codex"), ("claude", "claude"))
            if shutil.which(agent)
        }
        if not commands:
            raise ValueError(
                "Install and sign in to Codex or Claude first, then run agent-bridge setup."
            )
        create_config(config, {"commands": commands})
    for integration, key in (("slack", "projects"), ("github", "repos")):
        path = home / "integrations" / integration / "config.json"
        if not path.exists():
            create_config(path, {key: {}})
    return validate(home, binary)["keywords"]
