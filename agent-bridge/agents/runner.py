from contextlib import contextmanager
import json
import subprocess
import sys
from threading import Thread
from uuid import UUID

from errors import HookError, classify

LIMIT = 1024 * 1024


def diagnostics(process: subprocess.Popen, tail: bytearray) -> None:
    while chunk := process.stderr.read1(65536):
        tail.extend(chunk)
        del tail[:-65536]


@contextmanager
def runner(provider: str, command: list[str], stdin):
    try:
        process = subprocess.Popen(
            command, stdin=stdin, stdout=subprocess.PIPE, stderr=subprocess.PIPE
        )
    except FileNotFoundError:
        raise HookError("missing_cli", provider) from None
    tail = bytearray()
    reader = Thread(target=diagnostics, args=(process, tail), daemon=True)
    reader.start()
    try:
        yield process
    except (EOFError, BrokenPipeError):
        reader.join(timeout=1)
        raise classify(tail.decode(errors="replace"), provider) from None
    finally:
        if process.stdin:
            try:
                process.stdin.close()
            except BrokenPipeError:
                pass
        process.stdout.close()
        try:
            process.wait(timeout=5)
        except subprocess.TimeoutExpired:
            process.terminate()
            try:
                process.wait(timeout=2)
            except subprocess.TimeoutExpired:
                process.kill()
                process.wait()
        reader.join(timeout=1)
        if not reader.is_alive():
            process.stderr.close()


def reply(provider: str, session: str, answer: str) -> None:
    if not isinstance(session, str) or not 1 <= len(session) <= 200 or not session.strip():
        raise HookError("invalid_response", provider)
    if len(sys.argv) == 2 and session != sys.argv[1]:
        raise HookError("session_invalid", provider)
    if not isinstance(answer, str) or not answer.strip() or len(answer) > 12000:
        raise HookError("invalid_response", provider)
    result = {"session_id": session, "answer": answer}
    try:
        if str(UUID(session)) == session.lower():
            prefix = "codex://threads/" if provider == "Codex" else "claude://resume?session="
            result["chat_url"] = prefix + session
    except ValueError:
        pass
    print(json.dumps(result))
