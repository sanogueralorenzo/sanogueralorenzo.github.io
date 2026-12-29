from contextlib import suppress
import json
import os
import signal
import subprocess
from threading import Thread, Timer
from typing import IO

from errors import HookError, classify
from runner import LIMIT, Reply, is_uuid, main, runner, validate_session


def timeout(*_) -> None:
    raise HookError("timeout", "Codex")


def rename(thread: str, title: str) -> None:
    with suppress(OSError, ValueError), subprocess.Popen(
        ["codex", "app-server", "--stdio"],
        stdin=subprocess.PIPE,
        stdout=subprocess.PIPE,
        stderr=subprocess.DEVNULL,
    ) as server:
        stdin, stdout = server.stdin, server.stdout
        assert stdin and stdout

        def send(message: dict) -> None:
            stdin.write(json.dumps(message).encode() + b"\n")
            stdin.flush()

        timer = Timer(5, server.kill)
        timer.start()
        try:
            client = {"name": "agent-bridge", "version": "1"}
            send({"id": 1, "method": "initialize", "params": {"clientInfo": client}})
            while line := stdout.readline(LIMIT + 1):
                if len(line) > LIMIT:
                    break
                match json.loads(line):
                    case {"id": 1, "result": _}:
                        send({"method": "initialized"})
                        params = {"threadId": thread, "name": title}
                        send({"id": 2, "method": "thread/name/set", "params": params})
                    case {"id": 2} | {"id": 1, "error": _}:
                        break
        finally:
            stdin.close()
            server.wait()
            timer.cancel()


def read_turn(stream: IO[bytes], session: str | None, title: str | None) -> Reply:
    thread = None
    answer = None
    failure = None
    started = False
    completed = False
    while line := stream.readline(LIMIT + 1):
        if len(line) > LIMIT:
            raise HookError("output_limit", "Codex")
        match json.loads(line):
            case {"type": "thread.started", "thread_id": str(value)}:
                if thread is not None or not is_uuid(value):
                    raise HookError("invalid_response", "Codex")
                validate_session("Codex", value, session)
                thread = value
                print(json.dumps({"type": "session", "session_id": thread}), flush=True)
                if title:
                    with suppress(RuntimeError):
                        Thread(target=rename, args=(thread, title), daemon=True).start()
            case {"type": "turn.started"}:
                if not thread or started:
                    raise HookError("invalid_response", "Codex")
                started = True
                signal.alarm(0)
            case {"type": "item.completed", "item": {"type": "agent_message", "text": str(text)} as item}:
                if started and not completed and item.get("phase") in (None, "final_answer"):
                    answer = text
            case {"type": "error", "message": str(message)}:
                failure = classify(message, "Codex")
            case {"type": "turn.failed", "error": error}:
                raise classify(str(error), "Codex")
            case {"type": "turn.completed"}:
                if not started or completed:
                    raise HookError("invalid_response", "Codex")
                completed = True
            case dict():
                continue
            case _:
                raise HookError("invalid_response", "Codex")
    if not completed:
        if failure:
            raise failure
        raise EOFError
    if not thread or answer is None:
        raise HookError("invalid_response", "Codex")
    return Reply(thread, answer)


def run(session: str | None, title: str | None) -> Reply:
    command = ["codex", "exec", "-C", os.getcwd(), "--json", "--skip-git-repo-check"]
    if session is not None:
        if not is_uuid(session):
            raise HookError("session_invalid", "Codex")
        command.extend(["resume", session])
    command.append("-")
    signal.signal(signal.SIGALRM, timeout)
    with runner("Codex", command) as process:
        assert process.stdout is not None
        signal.alarm(30)
        try:
            return read_turn(process.stdout, session, title)
        finally:
            signal.alarm(0)


if __name__ == "__main__":
    main("Codex", run)
