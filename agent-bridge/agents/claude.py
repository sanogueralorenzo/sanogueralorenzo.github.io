import json
import sys

from errors import HookError, classify, report
from runner import LIMIT, reply, runner


def run() -> None:
    if len(sys.argv) > 2:
        raise HookError("invalid_response", "Claude")
    command = ["claude", "-p", "--output-format", "json"]
    if len(sys.argv) == 2:
        command.extend(["--resume", sys.argv[1]])
    with runner("Claude", command, sys.stdin) as process:
        data = process.stdout.read(LIMIT + 1)
        if len(data) > LIMIT:
            raise HookError("output_limit", "Claude")
        try:
            response = json.loads(data)
        except ValueError:
            if not process.wait():
                raise HookError("invalid_response", "Claude") from None
            response = {"result": data.decode(errors="replace")}
        if not isinstance(response, dict):
            raise HookError("invalid_response", "Claude")
        if process.wait() or response.get("is_error"):
            error = classify(str(response.get("result", "")), "Claude")
            if error.code == "command_failed":
                raise EOFError
            raise error
    reply("Claude", response.get("session_id"), response.get("result"))


if __name__ == "__main__":
    try:
        run()
    except (OSError, ValueError, RuntimeError) as error:
        raise SystemExit(report(error, "Claude"))
