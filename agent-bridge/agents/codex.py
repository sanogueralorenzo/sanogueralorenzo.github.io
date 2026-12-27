import json
import os
import signal
import subprocess
import sys
from uuid import UUID

from errors import HookError, classify, report
from runner import LIMIT, reply, runner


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


class AppServer:
    def __init__(self, process: subprocess.Popen):
        self.process = process
        self.serial = 0

    def send(self, message: dict) -> None:
        self.process.stdin.write(json.dumps(message).encode() + b"\n")
        self.process.stdin.flush()

    def receive(self) -> dict:
        line = self.process.stdout.readline(LIMIT + 1)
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

    def request(self, method: str, params: dict, turn: "Turn | None" = None) -> dict:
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

    def consume(self, event: dict) -> None:
        params = event.get("params")
        if not isinstance(params, dict) or params.get("threadId") != self.thread:
            return
        match event.get("method"), params:
            case "item/completed", {"turnId": turn, "item": {"type": "agentMessage", "text": str(text)} as item}:
                if item.get("phase") not in (None, "final_answer") or self.id and turn != self.id:
                    return
                self.answers[identifier(turn)] = text if len(text) <= 12000 else None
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
        self.id = identifier(response["turn"]["id"])
        while self.id not in self.completed:
            self.consume(server.receive())
        if error := self.completed[self.id]:
            raise error
        answer = self.answers[self.id]
        if answer is None:
            raise HookError("output_limit", "Codex")
        return answer


def run() -> None:
    if len(sys.argv) > 2:
        raise HookError("invalid_response", "Codex")
    prompt = sys.stdin.read()
    cwd = os.getcwd()
    signal.signal(signal.SIGALRM, timeout)
    with runner("Codex", ["codex", "app-server", "--listen", "stdio://"], subprocess.PIPE) as process:
        server = AppServer(process)
        server.request("initialize", {
            "clientInfo": {"name": "agent_bridge", "title": "Agent Bridge", "version": "1"},
            "capabilities": {"optOutNotificationMethods": SKIP},
        })
        server.send({"method": "initialized", "params": {}})
        if len(sys.argv) == 2:
            result = server.request("thread/resume", {
                "cwd": cwd, "threadId": sys.argv[1], "excludeTurns": True,
            })
        else:
            result = server.request("thread/start", {"cwd": cwd})
        thread = identifier(result["thread"]["id"])
        if str(UUID(thread)) != thread.lower():
            raise HookError("invalid_response", "Codex")
        if len(sys.argv) == 2 and thread != sys.argv[1]:
            raise HookError("session_invalid", "Codex")
        print(json.dumps({"type": "session", "session_id": thread}), flush=True)
        del result
        answer = Turn(thread).run(server, cwd, prompt)
    reply("Codex", thread, answer)


if __name__ == "__main__":
    try:
        run()
    except (OSError, ValueError, KeyError, TypeError, RuntimeError) as error:
        raise SystemExit(report(error, "Codex"))
