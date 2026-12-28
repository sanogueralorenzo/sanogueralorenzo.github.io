"""Prepare the shared extension and command launcher."""

from pathlib import Path
import shlex
import sys

from extension import prepare
from build import build
from service import stop
from configuration import configure


def launcher(home, checkout):
    target = Path.home() / ".local/bin/agent-bridge"
    target.parent.mkdir(parents=True, exist_ok=True)
    command = " ".join(
        shlex.quote(str(arg)) for arg in [sys.executable, checkout / "cli.py"]
    )
    target.write_text(
        "#!/bin/sh\nexport AGENT_BRIDGE_HOME="
        + shlex.quote(str(home))
        + "\nexec "
        + command
        + ' "$@"\n'
    )
    target.chmod(0o700)
    return target


def setup(home, checkout):
    stop(home)
    binary = build(home, checkout)
    keywords = configure(home, checkout, binary)
    extension = prepare(checkout, home)
    executable = launcher(home, checkout)
    print("Agent Bridge installed with keywords " + " / ".join(keywords))
    print(f"Settings file: {home / 'config.json'}")
    print("1. Open chrome://extensions or edge://extensions and enable Developer mode.")
    print(f"2. Choose Load unpacked and select {extension}")
    print("3. Configure at least one Slack project or GitHub repository:")
    print(f"   Slack:  {home / 'integrations/slack/config.json'}")
    print(f"   GitHub: {home / 'integrations/github/config.json'}")
    print(f"4. Run {shlex.quote(str(executable))} start")
    print("5. Open the extension popup within ten minutes to pair.")
