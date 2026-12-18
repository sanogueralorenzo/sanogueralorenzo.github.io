#!/bin/sh
set -eu
cd "$(dirname "$0")"
python3 - "$@" <<'PY'
import json
import os
import shlex
import shutil
import sys
from pathlib import Path

if sys.version_info < (3, 11):
    sys.exit("Install Python 3.11 or newer first.")

config = Path(os.getenv("XDG_CONFIG_HOME", Path.home() / ".config"))
root = Path(os.getenv("REX_CONFIG", config / "rex/init.lua")).expanduser().parent.resolve()
script = root / "codex-notify.py"
wrapper = root / "codex.zsh"
rc = Path(os.getenv("ZDOTDIR", Path.home())) / ".zshrc"
line = f'[[ $TERM_PROGRAM == rex && -n $REX_BLOCK ]] && source {shlex.quote(str(wrapper))}\n'
content = rc.read_text() if rc.exists() else ""

if sys.argv[1:] == ["--uninstall"]:
    if line in content:
        rc.write_text(content.replace(line, ""))
    for path in (script, wrapper):
        path.unlink(missing_ok=True)
    print("Removed Rex notifications. Open a new tab to apply.")
elif sys.argv[1:]:
    sys.exit("Usage: ./install.sh [--uninstall]")
else:
    root.mkdir(parents=True, exist_ok=True)
    shutil.copyfile("notify.py", script)
    hook = shlex.quote("notify=" + json.dumps([sys.executable, str(script)]))
    wrapper.write_text(
        f"""codex() {{
    command codex -c {hook} -c 'tui.notifications=["approval-requested"]' "$@"
}}
"""
    )
    if line not in content:
        rc.write_text(line + content)
    print("Installed Rex notifications. Open a new tab to apply.")
PY
