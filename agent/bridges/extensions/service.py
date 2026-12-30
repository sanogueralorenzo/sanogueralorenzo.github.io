"""Explicitly start and stop the shared bridge; never register automatic startup."""

from contextlib import contextmanager
import fcntl
from http.client import HTTPConnection, HTTPException
import json
import os
import signal
import subprocess
import time

PORT = 19736


def command(home):
    return [
        str(home / "bin/agent-bridge"), "serve", "--home", str(home),
        "--port", str(PORT),
    ]


def health(expected_pid=None):
    connection = HTTPConnection("127.0.0.1", PORT, timeout=1)
    try:
        connection.request("GET", "/health")
        response = connection.getresponse()
        value = json.loads(response.read())
        return (
            value
            if response.status == 200
            and isinstance(value, dict)
            and value.get("service") == "agent-bridge"
            and (expected_pid is None or value.get("pid") == expected_pid)
            else None
        )
    except (OSError, ValueError, HTTPException):
        return None
    finally:
        connection.close()


@contextmanager
def control(home):
    with (home / "bridge.lock").open("a", encoding="utf-8") as lock:
        os.chmod(lock.name, 0o600)
        fcntl.flock(lock, fcntl.LOCK_EX)
        yield


def running(home):
    path = home / "bridge.pid"
    if not path.exists():
        return None
    try:
        pid = int(path.read_text().strip())
        if pid <= 1:
            raise ValueError()
    except ValueError:
        raise ValueError(f"Invalid process record: {path}") from None
    # Never signal an unrelated process if a stale PID has been reused.
    result = subprocess.run(
        ["ps", "-ww", "-p", str(pid), "-o", "args="], capture_output=True, text=True
    )
    if result.returncode == 0 and result.stdout.strip() == " ".join(command(home)).strip():
        return pid
    return None


def start(home):
    from update import refresh

    if not (home / "config.json").is_file():
        raise ValueError("Agent Bridge is not set up. Run agent-bridge setup.")
    with control(home):
        pid = running(home)
        if pid:
            if not health(pid):
                raise RuntimeError("Agent Bridge is running but unresponsive. Check the log.")
            print("Agent Bridge is already running.")
            return
        if health():
            raise RuntimeError(
                f"Another bridge is using port {PORT}. Stop it before starting this one."
            )
        refresh(home)
        logs = home / "logs"
        logs.mkdir(parents=True, exist_ok=True, mode=0o700)
        logs.chmod(0o700)
        log = logs / "bridge.log"
        if log.exists() and log.stat().st_size >= 1024 * 1024:
            log.replace(logs / "bridge.previous.log")
        with log.open("ab") as output:
            offset = output.tell()
            log.chmod(0o600)
            process = subprocess.Popen(
                command(home), cwd=home, stdin=subprocess.DEVNULL,
                stdout=output, stderr=subprocess.STDOUT, start_new_session=True,
            )
        record = home / "bridge.pid"
        try:
            record.write_text(str(process.pid) + "\n")
            record.chmod(0o600)
            deadline = time.monotonic() + 8
            while process.poll() is None and time.monotonic() < deadline:
                if health(process.pid):
                    print("Agent Bridge started. Run agent-bridge stop to turn it off.")
                    return
                time.sleep(0.1)
            if process.poll() is not None:
                with log.open("rb") as output:
                    output.seek(offset)
                    message = output.readline().decode(errors="replace").strip()
                if message.startswith("Agent Bridge: "):
                    raise RuntimeError(message.removeprefix("Agent Bridge: "))
            raise RuntimeError(f"Bridge did not start. Check {log}, then run agent-bridge status.")
        except BaseException:
            if process.poll() is None:
                process.terminate()
            process.wait(timeout=10)
            record.unlink(missing_ok=True)
            raise


def stop(home):
    if not home.is_dir():
        print("Agent Bridge is stopped.")
        return
    with control(home):
        pid = running(home)
        if pid:
            try:
                os.kill(pid, signal.SIGTERM)
            except ProcessLookupError:
                pass
            deadline = time.monotonic() + 10
            while running(home):
                if time.monotonic() >= deadline:
                    raise RuntimeError("Bridge is still stopping. Check its log, then run agent-bridge stop again.")
                time.sleep(0.1)
        (home / "bridge.pid").unlink(missing_ok=True)
        print("Agent Bridge is stopped.")
