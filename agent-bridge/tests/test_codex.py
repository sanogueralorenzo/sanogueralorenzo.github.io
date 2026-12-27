import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest


ADAPTER = Path(__file__).resolve().parents[1] / "agents/codex.py"
SESSION = "00000000-0000-4000-8000-000000000001"
FAKE = r'''
import json, os, sys, time
from pathlib import Path
root = Path(__file__).parent
session = "00000000-0000-4000-8000-000000000001"
mode = (root / "mode").read_text()
def send(value):
    print(json.dumps(value), flush=True)
(root / "request").write_text(json.dumps([sys.argv[1:], os.getcwd(), sys.stdin.read()]))
if mode == "busy":
    print("thread already has an active writer fixture-private-secret", file=sys.stderr)
else:
    send({"type": "thread.started", "thread_id": session})
    if mode == "slow":
        while not (root / "release").exists():
            time.sleep(.01)
    send({"type": "turn.started"})
    if mode == "approval":
        send({"type": "turn.failed", "error": {"message": "approval required fixture-private-secret"}})
    else:
        for phase, text in [("commentary", "Do not post progress"), ("final_answer", "fixture answer")]:
            send({"type": "item.completed", "item": {"type": "agent_message", "phase": phase, "text": text}})
        send({"type": "turn.completed"})
(root / "closed").write_text(str(os.getpid()))
sys.exit(int(mode in ("busy", "approval")))
'''


class CodexTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name).resolve()
        self.workspace = self.root / "project with spaces"
        self.workspace.mkdir()
        cli = self.root / "codex"
        cli.write_text("#!" + sys.executable + "\n" + FAKE)
        cli.chmod(0o700)
        self.env = {**os.environ, "PATH": str(self.root) + os.pathsep + os.environ["PATH"]}

    def tearDown(self):
        self.temp.cleanup()

    def run_adapter(self, mode="success", session=None):
        (self.root / "mode").write_text(mode)
        result = subprocess.run(
            [sys.executable, str(ADAPTER), *([session] if session else [])],
            input="fixture request", text=True, capture_output=True,
            cwd=self.workspace, env=self.env, timeout=10,
        )
        self.assertTrue((self.root / "closed").exists(), "Return only after runner exit")
        with self.assertRaises(ProcessLookupError):
            os.kill(int((self.root / "closed").read_text()), 0)
        self.assertNotIn("fixture-private-secret", result.stdout + result.stderr)
        output = [json.loads(line) for line in result.stdout.splitlines()]
        if mode != "busy":
            self.assertEqual(output[0], {"type": "session", "session_id": SESSION})
        return result, output[-1]

    def test_start_and_resume_keep_cwd_identity_and_only_the_final_answer(self):
        for session in (None, SESSION):
            with self.subTest(session=session):
                result, reply = self.run_adapter(session=session)
                self.assertEqual(result.returncode, 0, result.stderr)
                self.assertEqual(reply, {"session_id": SESSION, "answer": "fixture answer", "chat_url": f"codex://threads/{SESSION}"})
                args, cwd, prompt = json.loads((self.root / "request").read_text())
                expected = ["exec", "-C", str(self.workspace), "--json", "--skip-git-repo-check"]
                if session:
                    expected.extend(["resume", SESSION])
                self.assertEqual(args, expected + ["-"])
                self.assertEqual(cwd, str(self.workspace))
                self.assertEqual(prompt, "fixture request")

    def test_busy_session_reports_actionable_error_without_starting_another_turn(self):
        result, reply = self.run_adapter(mode="busy", session=SESSION)
        self.assertEqual(result.returncode, 1)
        self.assertEqual(reply["error"], {"code": "session_busy", "provider": "Codex"})
        self.assertEqual(len(result.stdout.splitlines()), 1)

    def test_session_is_flushed_while_turn_start_is_still_pending(self):
        import select
        (self.root / "mode").write_text("slow")
        process = subprocess.Popen(
            [sys.executable, str(ADAPTER)], stdin=subprocess.PIPE,
            stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True,
            cwd=self.workspace, env=self.env,
        )
        try:
            process.stdin.write("fixture request")
            process.stdin.close()
            process.stdin = None
            self.assertTrue(select.select([process.stdout], [], [], 5)[0])
            self.assertEqual(json.loads(process.stdout.readline()), {"type": "session", "session_id": SESSION})
            self.assertIsNone(process.poll())
            self.assertFalse((self.root / "closed").exists())
            (self.root / "release").touch()
            stdout, stderr = process.communicate(timeout=10)
            self.assertEqual(process.returncode, 0, stderr)
            self.assertEqual(json.loads(stdout)["answer"], "fixture answer")
        finally:
            (self.root / "release").touch()
            if process.poll() is None:
                process.kill()
            process.communicate(timeout=10)

    def test_explicit_approval_failure_is_reported_without_auto_approving(self):
        result, reply = self.run_adapter(mode="approval")
        self.assertEqual(result.returncode, 1)
        self.assertEqual(reply["error"]["code"], "permission_required")
        args, _, _ = json.loads((self.root / "request").read_text())
        self.assertEqual(args, ["exec", "-C", str(self.workspace), "--json", "--skip-git-repo-check", "-"])


if __name__ == "__main__":
    unittest.main()
