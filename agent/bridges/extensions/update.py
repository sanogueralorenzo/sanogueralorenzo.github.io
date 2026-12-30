import os
from pathlib import Path
import subprocess
import sys


def pull(checkout):
    def git(*args):
        return subprocess.run(
            ["git", "-C", str(checkout), *args],
            env={**os.environ, "GIT_TERMINAL_PROMPT": "0"},
            check=True, capture_output=True, text=True, timeout=15,
        ).stdout.strip()

    try:
        if git("status", "--porcelain"):
            print(f"Skipping automatic pull. Local edits in {checkout}.", file=sys.stderr)
            return
        git("pull", "--quiet", "--ff-only", "origin", "main")
    except (OSError, subprocess.SubprocessError):
        print("Could not update Agent Bridge. Using the local checkout.", file=sys.stderr)


def refresh(home):
    checkout = Path(__file__).resolve().parent
    if checkout == home / "source/agent/bridges/extensions":
        pull(checkout)

    from build import build
    from extension import prepare

    if not (home / "bin/agent-bridge").is_symlink():
        build(home, checkout)
    prepare(checkout, home)
