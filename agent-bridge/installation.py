"""Prepare the shared extension and command launcher."""

from pathlib import Path
import shlex
import subprocess
import sys

from extension import prepare
from build import build
from safari import APP
from service import stop
from slack.setup import configure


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


def setup(home, checkout, workspace, *, safari=False):
    if safari or (sys.platform == "darwin" and APP.exists()):
        from safari.install import install

        install(checkout)
    stop(home)
    binary = build(home, checkout)
    keywords = configure(home, checkout / "slack", workspace, binary)
    extension = prepare(checkout, home)
    executable = launcher(home, checkout)
    print("Agent Bridge is set up and stopped. Keywords: " + " / ".join(keywords))
    print(f"Configuration: {home / 'integrations/slack/config.json'}")
    print("Slack attaches automatically. Keep one Slack tab open; no listening toggle.")
    if not safari:
        print(f"Extension folder: {extension}")
        print("In Chrome, use Developer mode → Load unpacked.")
    if sys.platform == "darwin":
        if APP.exists():
            if safari:
                subprocess.run(["/usr/bin/open", APP], check=True)
            print(f"Safari app: {APP}")
            print("Enable Agent Bridge in Safari, then open its popup after starting the bridge.")
        else:
            print("For Safari 26+, run agent-bridge setup --safari.")
    print("Open the extension within ten minutes of starting to pair automatically.")
    print("After updates, refresh your Slack or GitHub tabs. In Chrome, reload the extension first.")
    print(f"Start when ready: {executable} start")
    print(f"Check integration status: {executable} status")
