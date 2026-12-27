from collections.abc import Callable, Iterator
from contextlib import contextmanager
import json
import subprocess
import sys
from threading import Thread
from typing import BinaryIO, NamedTuple
from uuid import UUID

from errors import HookError, classify, report

LIMIT = 1024 * 1024
ANSWER_LIMIT = 12000


class Reply(NamedTuple):
    session_id: str
    answer: str


def diagnostics(stream: BinaryIO, tail: bytearray) -> None:
    while chunk := stream.read(65536):
        tail.extend(chunk)
        del tail[:-65536]


def stop(process: subprocess.Popen[bytes]) -> None:
    if process.stdin:
        try:
            process.stdin.close()
        except BrokenPipeError:
            pass
    if process.stdout:
        process.stdout.close()
    if process.returncode is not None:
        return
    try:
        process.wait(timeout=5)
    except subprocess.TimeoutExpired:
        process.terminate()
        try:
            process.wait(timeout=2)
        except subprocess.TimeoutExpired:
            process.kill()
            process.wait()


@contextmanager
def runner(provider: str, command: list[str], *, interactive: bool = False) -> Iterator[subprocess.Popen[bytes]]:
    try:
        process = subprocess.Popen(
            command, stdin=subprocess.PIPE if interactive else None,
            stdout=subprocess.PIPE, stderr=subprocess.PIPE,
        )
    except FileNotFoundError:
        raise HookError("missing_cli", provider) from None
    tail = bytearray()
    reader = Thread(target=diagnostics, args=(process.stderr, tail), daemon=True)
    reader.start()
    failed = False
    try:
        yield process
    except (EOFError, BrokenPipeError):
        failed = True
    except HookError as error:
        if error.code != "command_failed":
            raise
        failed = True
    finally:
        stop(process)
        reader.join(timeout=1)
        if not reader.is_alive() and process.stderr:
            process.stderr.close()
    if failed or process.returncode:
        raise classify(tail.decode(errors="replace"), provider)


def validate_session(provider: str, session: str, expected: str | None) -> None:
    if not session.strip() or len(session) > 200:
        raise HookError("invalid_response", provider)
    if expected is not None and session != expected:
        raise HookError("session_invalid", provider)


def reply(provider: str, response: Reply, expected: str | None) -> None:
    session, answer = response
    validate_session(provider, session, expected)
    if not answer.strip():
        raise HookError("invalid_response", provider)
    if len(answer) > ANSWER_LIMIT:
        raise HookError("output_limit", provider)
    result = {"session_id": session, "answer": answer}
    try:
        if str(UUID(session)) == session.lower():
            prefix = "codex://threads/" if provider == "Codex" else "claude://resume?session="
            result["chat_url"] = prefix + session
    except ValueError:
        pass
    print(json.dumps(result))


def main(provider: str, run: Callable[[str | None], Reply]) -> None:
    try:
        if len(sys.argv) > 2:
            raise HookError("invalid_response", provider)
        session = sys.argv[1] if len(sys.argv) == 2 else None
        reply(provider, run(session), session)
    except OSError:
        raise SystemExit(report(HookError("command_failed", provider), provider))
    except (ValueError, KeyError, TypeError, RuntimeError) as error:
        raise SystemExit(report(error, provider))
