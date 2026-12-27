"""Return fixed error codes; the Rust bridge owns public diagnostic messages."""

import json
import re


class HookError(RuntimeError):
    def __init__(self, code: str, provider: str) -> None:
        self.code = code
        self.provider = provider
        super().__init__(code)


def classify(output: str, provider: str) -> HookError:
    text = output.lower()
    text = re.sub(r"\b[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}\b", "", text)
    for code, markers in [
        ("repository_required", ("not inside a trusted directory",)),
        (
            "session_busy",
            ("already has an active writer", "conversation is open in another"),
        ),
        (
            "auth_required",
            (
                "token has expired",
                "token expired",
                "oauth token",
                "authentication_error",
                "invalid api key",
                "not logged in",
                "please run /login",
                "unauthorized",
                "401",
            ),
        ),
        (
            "usage_limit",
            (
                "rate_limit",
                "rate limit",
                "usage limit",
                "credit balance",
                "quota exceeded",
                "429",
            ),
        ),
        (
            "permission_required",
            (
                "permission denied",
                "requires approval",
                "approval required",
                "not trusted",
            ),
        ),
        (
            "session_invalid",
            (
                "session not found",
                "no conversation found",
                "invalid session",
                "thread not found",
                "no rollout found for thread id",
            ),
        ),
    ]:
        if any(marker in text for marker in markers):
            return HookError(code, provider)
    return HookError("command_failed", provider)


def report(error: Exception, provider: str) -> int:
    safe = error if isinstance(error, HookError) else HookError("invalid_response", provider)
    print(json.dumps({"error": {"code": safe.code, "provider": safe.provider}}))
    return 1
