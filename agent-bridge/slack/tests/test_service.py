import contextlib
from concurrent.futures import ThreadPoolExecutor
import io
import json
import os
from pathlib import Path
import socket
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
import service
from support import bridge_binary, configuration


class ServiceTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(prefix="agent-bridge-manual-")
        self.home = Path(self.temp.name).resolve() / "app with spaces"
        self.home.mkdir()
        folder = self.home / "integrations/slack"
        folder.mkdir(parents=True)
        (folder / "config.json").write_text(json.dumps(configuration(self.home)))
        binary = self.home / "bin/agent-bridge"
        binary.parent.mkdir()
        binary.symlink_to(bridge_binary())
        with socket.socket() as listener:
            listener.bind(("127.0.0.1", 0))
            port = listener.getsockname()[1]
        self.port = patch("service.PORT", port)
        self.port.start()
        self.output = contextlib.redirect_stdout(io.StringIO())
        self.output.__enter__()
        self.children = []
        popen = subprocess.Popen

        def track(*args, **kwargs):
            child = popen(*args, **kwargs)
            # subprocess.run also uses Popen; retain only bridge launches.
            if kwargs.get("start_new_session"):
                self.children.append(child)
            return child

        self.spawn = patch("service.subprocess.Popen", side_effect=track)
        self.spawn.start()

    def tearDown(self):
        try:
            service.stop(self.home)
        finally:
            for child in self.children:
                if child.poll() is None:
                    child.terminate()
                child.wait(timeout=10)
            self.spawn.stop()
            self.output.__exit__(None, None, None)
            self.port.stop()
            self.temp.cleanup()

    def test_stale_pid_cannot_signal_an_unrelated_process(self):
        record = self.home / "bridge.pid"
        record.write_text(str(os.getpid()))
        with patch("service.os.kill") as kill:
            service.stop(self.home)
        kill.assert_not_called()
        self.assertFalse(record.exists())
        record.write_text(str(os.getpid()))
        service.start(self.home)
        self.assertNotEqual(service.running(self.home), os.getpid())

    def test_simultaneous_starts_launch_only_one_bridge(self):
        with ThreadPoolExecutor(max_workers=2) as pool:
            results = [pool.submit(service.start, self.home) for _ in range(2)]
            for result in results:
                result.result(timeout=15)
        self.assertEqual(len(self.children), 1)
        self.assertEqual(service.running(self.home), self.children[0].pid)

    def test_cli_start_exits_while_bridge_runs_until_cli_stop(self):
        root = Path(__file__).resolve().parents[2]
        code = (
            "import sys; sys.path.insert(0, sys.argv.pop(1)); "
            "import service; service.PORT=int(sys.argv.pop(1)); "
            "from cli import main; main()"
        )
        def invoke(action):
            return subprocess.run(
                [sys.executable, "-c", code, str(root), str(service.PORT), action,
                 "--home", str(self.home)],
                capture_output=True, text=True, timeout=15,
            )
        result = invoke("start")
        self.assertEqual(result.returncode, 0, result.stderr)
        pid = service.running(self.home)
        self.assertIsNotNone(pid)
        self.assertEqual(os.getpgid(pid), pid)
        result = invoke("status")
        self.assertIn("Agent Bridge: running", result.stdout)
        result = invoke("start")
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(service.running(self.home), pid)
        result = invoke("stop")
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIsNone(service.running(self.home))
        self.assertIsNone(service.health())

    def test_crash_is_not_restarted_and_next_start_recovers_stale_pid(self):
        service.start(self.home)
        child = self.children[0]
        child.kill()
        child.wait(timeout=5)
        self.assertIsNone(service.running(self.home))
        self.assertIsNone(service.health())
        self.assertEqual(len(self.children), 1)
        service.start(self.home)
        self.assertNotEqual(service.running(self.home), child.pid)
