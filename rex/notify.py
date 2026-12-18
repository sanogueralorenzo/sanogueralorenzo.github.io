import json
import os
import re
import subprocess
import sys
import time
import tomllib
from pathlib import Path


def rex(*args):
    try:
        result = subprocess.run(
            ["rex", "--autostart=false", "--timeout", "1s", *args],
            capture_output=True, timeout=2, check=True,
        )
        return json.loads(result.stdout)
    except (OSError, subprocess.SubprocessError, ValueError):
        return {}


def clean(text):
    text = re.sub(r"\x1b\[[0-?]*[ -/]*[@-~]", "", text)
    return " ".join("".join(c for c in text if c.isprintable() or c.isspace()).split())


def tab_title(block):
    raw = rex("block", "call", "-b", block, "title").get("title", "")
    name = re.sub(r"^[●○◉⏺\u2800-\u28ff\s]+", "", clean(raw))
    return name.rsplit(" | ", 1)[0].strip()


def title(block, event):
    prompts = event.get("input-messages", [])
    prompt = preview(prompts[0]) if len(prompts) == 1 else ""
    name = tab_title(block)
    deadline = time.monotonic() + 2
    while prompt and (name.endswith(("...", "…")) or prompt.startswith(name)):
        if time.monotonic() >= deadline:
            name = ""
            break
        time.sleep(0.25)
        name = tab_title(block)
    if name in {"", "Codex", "codex", "~", *Path(event.get("cwd", "")).parts}:
        session = rex("session", "inspect", block, "--json")
        name = clean(session.get("label", "")) or "Codex"
    return name.replace(";", ",")


def preview(message):
    text = re.sub(r"!?\[([^\]]*)\]\([^)]*\)", r"\1", message)
    text = re.sub(r"(?m)^\s*(?:```[^\n]*|#{1,6}\s+|[-* >]+\s+)", "", text)
    text = re.sub(r"(`+|\*\*|__|~~|\*)(.+?)\1", r"\2", text)
    text = clean(text)
    return text if len(text) <= 150 else text[:149].rstrip() + "…"


def notify(event):
    block = os.getenv("REX_BLOCK")
    if not block or os.getenv("TERM_PROGRAM") != "rex":
        return
    if event.get("type") != "agent-turn-complete" or event.get("client") not in (None, "codex-tui"):
        return
    prompts = event.get("input-messages", [])
    if len(prompts) == 1 and prompts[0].startswith("Generate a concise, single-line task title"):
        return
    body = preview(event.get("last-assistant-message") or "")
    if body:
        heading = title(block, event)
        with open("/dev/tty", "wb") as tty:
            tty.write(f"\033]777;notify;{heading};{body}\033\\".encode())


if __name__ == "__main__":
    payload = sys.argv[1]
    try:
        notify(json.loads(payload))
    finally:
        config = Path(os.getenv("CODEX_HOME", Path.home() / ".codex")) / "config.toml"
        if config.is_file():
            command = tomllib.loads(config.read_text()).get("notify")
            if command:
                os.execvp(command[0], [*command, payload])
