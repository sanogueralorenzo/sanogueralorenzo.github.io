import json

from errors import HookError, classify
from runner import LIMIT, Reply, main, runner


def command(session: str | None, title: str | None) -> tuple[str, ...]:
    base = ("claude", "-p", "--output-format", "json")
    if session is not None:
        return (*base, "--resume", session)
    return (*base, "--name", title) if title else base


def run(session: str | None, title: str | None) -> Reply:
    with runner("Claude", command(session, title)) as process:
        assert process.stdout is not None
        data = process.stdout.read(LIMIT + 1)
        if len(data) > LIMIT:
            raise HookError("output_limit", "Claude")
        failed = process.wait() != 0
        try:
            response = json.loads(data)
        except ValueError:
            if failed:
                raise classify(data.decode(errors="replace"), "Claude") from None
            raise
        match response:
            case {"result": str(text)} if failed or response.get("is_error") is True:
                raise classify(text, "Claude")
            case {"session_id": str(thread), "result": str(text)} if response.get("is_error", False) is False:
                return Reply(thread, text)
            case _:
                if failed:
                    raise EOFError
                raise HookError("invalid_response", "Claude")


if __name__ == "__main__":
    main("Claude", run)
