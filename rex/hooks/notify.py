import json
import os
import re
import subprocess
import sys


def clean(text):
    text = re.sub(r"\x1b\[[0-?]*[ -/]*[@-~]", "", text)
    return " ".join("".join(c for c in text if c.isprintable() or c.isspace()).split())


def preview(message):
    text = re.sub(r"!?\[([^\]]*)\]\([^)]*\)", r"\1", message)
    text = re.sub(r"(?m)^\s*(?:```[^\n]*|#{1,6}\s+|[-* >]+\s+)", "", text)
    text = re.sub(r"(`+|\*\*|__|~~|\*)(.+?)\1", r"\2", text)
    text = clean(text)
    return text if len(text) <= 150 else text[:149].rstrip() + "…"


def notify(block, body):
    pid = os.getppid()
    result = subprocess.check_output(
        ["rex", "--autostart=false", "--timeout", "1s", "block", "call", "-b", block, "title"],
        timeout=2,
    )
    tab = json.loads(result)
    owner = tab.get("owner") or {}
    if owner.get("pid") != pid or owner.get("name") != "codex":
        return

    title = re.sub(r"^[●○◉⏺\u2800-\u28ff\s]+", "", clean(tab["title"]))
    title = title.rsplit(" | ", 1)[0].strip().replace(";", ",")
    tty = subprocess.check_output(
        ["/bin/ps", "-p", str(pid), "-o", "tty="], text=True, timeout=1
    ).strip()
    if not re.fullmatch(r"ttys\d+", tty):
        return
    fd = os.open(f"/dev/{tty}", os.O_WRONLY | os.O_NOCTTY | os.O_NOFOLLOW)
    with os.fdopen(fd, "wb") as terminal:
        if terminal.isatty() and os.fstat(fd).st_uid == os.getuid():
            terminal.write(f"\033]777;notify;{title};{body}\033\\".encode())


def main():
    block = os.getenv("REX_BLOCK")
    if sys.platform != "darwin" or os.getenv("TERM_PROGRAM") != "rex" or not block:
        return
    event = json.load(sys.stdin)
    body = preview(event.get("last_assistant_message") or "")
    if body:
        notify(block, body)


if __name__ == "__main__":
    try:
        main()
    except (OSError, subprocess.SubprocessError, ValueError):
        pass
    print("{}")
