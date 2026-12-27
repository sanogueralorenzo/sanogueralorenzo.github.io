import json
import os
import signal
import subprocess
import sys
from uuid import UUID

from errors import HookError, classify
from runner import ANSWER_LIMIT, LIMIT, Reply, main, runner, validate_session


SKIP = [
    "thread/started", "thread/status/changed", "thread/tokenUsage/updated",
    "thread/name/updated", "thread/readState/changed", "thread/settings/updated",
    "thread/goal/updated", "thread/prediction/updated", "thread/queue/changed",
    "turn/started", "turn/diff/updated", "turn/plan/updated",
    "item/started", "item/agentMessage/delta", "item/plan/delta",
    "item/reasoning/summaryTextDelta", "item/reasoning/summaryPartAdded",
    "item/reasoning/textDelta", "item/commandExecution/outputDelta",
    "item/commandExecution/terminalInteraction", "item/fileChange/outputDelta",
    "item/fileChange/patchUpdated", "item/mcpToolCall/progress",
    "command/exec/outputDelta", "process/outputDelta", "hook/started", "hook/completed",
    "mcpServer/startupStatus/updated", "mcpServer/event/stream/notification",
    "account/rateLimits/updated", "serverRequest/resolved",
]


def timeout(*_) -> None:
    raise HookError("timeout", "Codex")


def identifier(value: object) -> str:
    if not isinstance(value, str) or not value or len(value) > 200:
        raise HookError("invalid_response", "Codex")
    return value


def response_id(result: dict[str, object], key: str) -> str:
    match result.get(key):
        case {"id": value}:
            return identifier(value)
        case _:
            raise HookError("invalid_response", "Codex")


class AppServer:
    def __init__(self, process: subprocess.Popen[bytes]):
        assert process.stdin is not None and process.stdout is not None
        self.stdin = process.stdin
        self.stdout = process.stdout
        self.serial = 0

    def send(self, message: dict[str, object]) -> None:
        self.stdin.write(json.dumps(message).encode() + b"\n")
        self.stdin.flush()

    def receive(self) -> dict[str, object]:
        line = self.stdout.readline(LIMIT + 1)
        if not line:
            raise EOFError
        if len(line) > LIMIT:
            raise HookError("output_limit", "Codex")
        message = json.loads(line)
        if not isinstance(message, dict):
            raise HookError("invalid_response", "Codex")
        if "id" in message and "method" in message:
            raise HookError("permission_required", "Codex")
        return message

    def request(self, method: str, params: dict[str, object], turn: "Turn | None" = None) -> dict[str, object]:
        self.serial += 1
        signal.alarm(30)
        try:
            self.send({"id": self.serial, "method": method, "params": params})
            while True:
                message = self.receive()
                if type(message.get("id")) is int and message["id"] == self.serial:
                    if "error" in message:
                        raise classify(str(message["error"]), "Codex")
                    result = message["result"]
                    if not isinstance(result, dict):
                        raise HookError("invalid_response", "Codex")
                    return result
                if turn is not None:
                    turn.consume(message)
        finally:
            signal.alarm(0)


class Turn:
    def __init__(self, thread: str):
        self.thread = thread
        self.id: str | None = None
        self.answers: dict[str, str | None] = {}
        self.completed: dict[str, HookError | None] = {}

    def consume(self, event: dict[str, object]) -> None:
        params = event.get("params")
        if not isinstance(params, dict) or params.get("threadId") != self.thread:
            return
        match event.get("method"), params:
            case "item/completed", {"turnId": turn, "item": {"type": "agentMessage", "text": str(text)} as item}:
                if item.get("phase") not in (None, "final_answer") or self.id and turn != self.id:
                    return
                self.answers[identifier(turn)] = text if len(text) <= ANSWER_LIMIT else None
            case "turn/completed", {"turn": {"id": turn, "status": status} as result}:
                if self.id and turn != self.id:
                    return
                error = None
                if status == "interrupted":
                    error = HookError("cancelled", "Codex")
                elif status != "completed":
                    error = classify(str(result.get("error")), "Codex")
                self.completed[identifier(turn)] = error
        if len(self.answers) + len(self.completed) > 16:
            raise HookError("output_limit", "Codex")

    def run(self, server: AppServer, cwd: str, prompt: str) -> str:
        response = server.request("turn/start", {
            "threadId": self.thread, "cwd": cwd,
            "input": [{"type": "text", "text": prompt}],
        }, self)
        self.id = response_id(response, "turn")
        while self.id not in self.completed:
            self.consume(server.receive())
        if error := self.completed[self.id]:
            raise error
        answer = self.answers[self.id]
        if answer is None:
            raise HookError("output_limit", "Codex")
        return answer


def run(session: str | None) -> Reply:
    prompt = sys.stdin.read()
    cwd = os.getcwd()
    signal.signal(signal.SIGALRM, timeout)
    with runner("Codex", ["codex", "app-server", "--listen", "stdio://"], interactive=True) as process:
        server = AppServer(process)
        server.request("initialize", {
            "clientInfo": {"name": "agent_bridge", "title": "Agent Bridge", "version": "1"},
            "capabilities": {"optOutNotificationMethods": SKIP},
        })
        server.send({"method": "initialized", "params": {}})
        if session is not None:
            result = server.request("thread/resume", {
                "cwd": cwd, "threadId": session, "excludeTurns": True,
            })
        else:
            result = server.request("thread/start", {"cwd": cwd})
        thread = response_id(result, "thread")
        if str(UUID(thread)) != thread.lower():
            raise HookError("invalid_response", "Codex")
        validate_session("Codex", thread, session)
        print(json.dumps({"type": "session", "session_id": thread}), flush=True)
        del result
        return Reply(thread, Turn(thread).run(server, cwd, prompt))


if __name__ == "__main__":
    main("Codex", run)
