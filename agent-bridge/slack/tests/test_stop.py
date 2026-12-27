"""Thread stop commands cancel work without losing native conversation state."""

from contextlib import closing
import json
from pathlib import Path
import sqlite3
import sys
import tempfile
import unittest

from support import Backend, configuration, dead, event, wait_until


class StopTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.home = Path(self.temp.name).resolve()
        self.addCleanup(self.temp.cleanup)

    def start(self, config):
        backend = Backend(self.home, config)
        self.addCleanup(backend.stop)
        return backend

    def submit(self, backend, **extra):
        return backend.request("POST", "/slack/run", event(**extra))["jobs"][0]

    def test_stop_kills_running_descendants_clears_queue_and_preserves_session_and_project(self):
        project = self.home / "project"
        project.mkdir()
        (self.home / "child.py").write_text('''import json,os,subprocess,sys,time
from pathlib import Path
child=subprocess.Popen([sys.executable,'-c','import time;time.sleep(30)'],start_new_session=True)
(Path(__file__).parent/'pids.json').write_text(json.dumps([os.getppid(),os.getpid(),child.pid]))
time.sleep(30)
''')
        script = self.home / "agent.py"
        script.write_text('''import json,os,subprocess,sys,time
from pathlib import Path
root=Path(__file__).parent
prompt=sys.stdin.read()
session=sys.argv[1] if len(sys.argv)>1 else 'early-session'
print(json.dumps({'type':'session','session_id':session}),flush=True)
with (root/'runs.jsonl').open('a') as log:
 log.write(json.dumps({'session':session,'cwd':os.getcwd(),'prompt':prompt,'resumed':len(sys.argv)>1})+'\\n')
if prompt.endswith('hold'):
 subprocess.Popen([sys.executable,str(root/'child.py')],start_new_session=True)
 time.sleep(30)
print(json.dumps({'session_id':session,'answer':'completed','chat_url':'codex://threads/00000000-0000-4000-8000-000000000001'}))
''')
        config = configuration(self.home)
        args = [sys.executable, str(script)]
        config["commands"] = {
            key: {"start": args, "resume": args + ["{session_id}"]}
            for key in ("chat", "claude")
        }
        config["projects"] = {"demo": str(project)}
        b = self.start(config)
        running = self.submit(b, text="chat demo hold")
        wait_until((self.home / "pids.json").exists)
        with closing(sqlite3.connect(self.home / "integrations/slack/sessions.sqlite3")) as db:
            wait_until(lambda: db.execute("SELECT count(*) FROM sessions").fetchone()[0] == 1)
            saved = db.execute("SELECT * FROM sessions").fetchone()
            queued = self.submit(b, ts="2000000002.000001", text="chat must not run")
            self.assertEqual(b.wait(queued, "queued")["status"], "queued")
            other = self.submit(b, channel="DOTHER", text="chat demo independent")
            b.wait(other)
            events = b.socket()
            self.addCleanup(events.close)
            stop_event = event(ts="2000000003.000001", text="ChAt\tSTOP ")
            stopped = b.request("POST", "/slack/run", stop_event)["jobs"][0]
            self.assertEqual({events.receive()["job"], events.receive()["job"]}, {running, queued})
            self.assertEqual(b.wait(stopped)["answer"], "Stopping chat requests in this thread.")
            for job in (running, queued):
                result = b.wait(job, "cancelled")
                self.assertNotIn("answer", result)
                self.assertEqual(b.request("POST", "/slack/claim", {"job": job}), {"claimed": False, "cancelled": True})
            pids = json.loads((self.home / "pids.json").read_text())
            wait_until(lambda: all(dead(pid) for pid in pids))
            self.assertEqual(db.execute("SELECT * FROM sessions WHERE thread=?", (saved[0],)).fetchone(), saved)
            self.assertEqual(
                b.wait(other)["answer"],
                "> [Codex ↗](codex://threads/00000000-0000-4000-8000-000000000001)\n>\n> completed",
            )
            self.assertIsNone(b.request("GET", "/health")["integrations"]["slack"]["error"])
            followup = self.submit(b, ts="2000000004.000001", text="chat continue", messages=[{"ts":"2000000002.000001","user":"UOTHER","text":"unfinished context"}])
            self.assertTrue(b.wait(followup)["answer"].startswith("> [Codex ↗]("))
            runs = [json.loads(line) for line in (self.home / "runs.jsonl").read_text().splitlines()]
            self.assertEqual(len(runs), 3)
            self.assertEqual(runs[-1]["session"], "early-session")
            self.assertTrue(runs[-1]["resumed"])
            self.assertEqual(runs[-1]["cwd"], str(project))
            self.assertIn("unfinished context", runs[-1]["prompt"])
            # Redelivering the same stop event cannot cancel newer work.
            self.assertEqual(b.request("POST", "/slack/run", stop_event)["jobs"][0], stopped)
            b.wait(followup)
            recovered = b.request("POST", "/slack/recover", {"team":"ETEST","user":"UTEST"})["requests"]
            self.assertEqual({item["id"] for item in recovered}, {running, queued, stopped, other, followup})
            for job in (running, queued):
                self.assertTrue(b.request("POST", "/slack/cleaned", {"submission": job})["ok"])
            recovered = b.request("POST", "/slack/recover", {"team":"ETEST","user":"UTEST"})["requests"]
            self.assertEqual({item["id"] for item in recovered}, {stopped, other, followup})
            b.stop()
            b.start()
            self.assertEqual(b.request("POST", "/slack/recover", {"team":"ETEST","user":"UTEST"}), {"requests":[]})

    def test_stop_withholds_unsent_answers_but_preserves_claimed_sends_and_other_scopes(self):
        config = configuration(self.home)
        config["commands"]["claude"] = config["commands"]["hook"]
        b = self.start(config)
        unsent = self.submit(b)
        b.wait(unsent)
        sending = self.submit(b, ts="2000000002.000001")
        b.wait(sending)
        self.assertTrue(b.request("POST", "/slack/claim", {"job": sending})["claimed"])
        others = [self.submit(b, **extra) for extra in (
            {"channel":"DOTHER"}, {"user":"UOTHER"}, {"team":"EOTHER"},
            {"ts":"2000000002.000002","thread_ts":"2000000002.000002"},
            {"ts":"2000000002.000003","text":"claude independent"},
        )]
        for job in others:
            b.wait(job)
        stopped = self.submit(b, ts="2000000003.000001", text="hook stop")
        b.wait(stopped)
        b.wait(unsent, "cancelled")
        b.wait(sending, "sending")
        for job in others:
            b.wait(job)
        b.wait(stopped)
        self.assertTrue(b.request("POST", "/slack/claim", {"job": stopped})["claimed"])
        self.assertFalse(b.request("POST", "/slack/claim", {"job": stopped})["claimed"])
        self.assertTrue(b.request("POST", "/slack/delivered", {"job":stopped,"ts":"2000000004.000001"})["ok"])
        idle = self.submit(b, ts="2000000005.000001", text="hook stop")
        self.assertEqual(b.wait(idle)["answer"], "No pending hook requests in this thread.")
        ordinary = self.submit(b, ts="2000000006.000001", text="hook stop using polling")
        self.assertEqual(b.wait(ordinary)["answer"], "synthetic answer")

    def test_stop_leaves_other_keywords_running_or_queued_in_the_same_thread(self):
        config = configuration(self.home, '''import json,sys,time
prompt=sys.stdin.read()
print(json.dumps({'type':'session','session_id':'synthetic-session'}),flush=True)
if prompt.endswith('hold'): time.sleep(30)
print(json.dumps({'session_id':'synthetic-session','answer':'completed'}))
''')
        # Identical adapter arguments still represent independently stoppable keywords.
        config["commands"] = {key: config["commands"]["hook"] for key in ("chat", "claude")}
        b = self.start(config)
        running = self.submit(b, text="CHAT workspace hold")
        b.wait(running, "running")
        queued = self.submit(b, ts="2000000002.000001", text="chat workspace queued")
        other = self.submit(b, ts="2000000003.000001", text="claude workspace queued")
        stopped_claude = self.submit(b, ts="2000000004.000001", text="ClAuDe\tSTOP")
        b.wait(other, "cancelled")
        b.wait(running, "running")
        b.wait(queued, "queued")
        self.assertEqual(b.wait(stopped_claude)["answer"], "Stopping claude requests in this thread.")
        remaining = self.submit(b, ts="2000000005.000001", text="claude workspace hold")
        b.wait(remaining, "queued")
        stopped_chat = self.submit(b, ts="2000000006.000001", text="chat stop")
        b.wait(running, "cancelled")
        b.wait(queued, "cancelled")
        b.wait(remaining, "running")
        self.assertEqual(b.wait(stopped_chat)["answer"], "Stopping chat requests in this thread.")
        # A second chat stop cannot interrupt the now-running Claude request.
        self.submit(b, ts="2000000007.000001", text="chat stop")
        b.wait(remaining, "running")
        self.submit(b, ts="2000000008.000001", text="claude stop")
        b.wait(remaining, "cancelled")
        for job in (running, queued, other, remaining, stopped_claude, stopped_chat):
            self.assertTrue(b.request("POST", "/slack/cleaned", {"submission": job})["ok"])
        recovered = b.request("POST", "/slack/recover", {"team":"ETEST","user":"UTEST"})["requests"]
        self.assertTrue(all(item["stop"] for item in recovered))

    def test_stop_bypasses_a_full_queue_and_frees_capacity(self):
        b = self.start(configuration(self.home, "import time;time.sleep(30)"))
        jobs = [self.submit(b, ts=f"2000000001.{i:06d}") for i in range(100)]
        with self.assertRaises(ValueError):
            self.submit(b, ts="2000000002.000001")
        stopped = self.submit(b, ts="2000000003.000001", text="hook stop")
        b.wait(stopped)
        for job in jobs:
            b.wait(job, "cancelled")
        following = self.submit(b, ts="2000000004.000001")
        b.wait(following, "running")

    def test_stop_uses_message_order_when_submissions_arrive_out_of_order(self):
        b = self.start(configuration(self.home))
        newer_request = self.submit(b, ts="2000000003.000002")
        b.wait(newer_request)
        stop = self.submit(b, ts="2000000003.000001", text="hook stop")
        self.assertEqual(b.wait(stop)["answer"], "No pending hook requests in this thread.")
        b.wait(newer_request)
        self.assertTrue(b.request("POST", "/slack/claim", {"job": stop})["claimed"])
        self.assertTrue(b.request("POST", "/slack/delivered", {
            "job": stop, "ts": "2000000004.000001",
        })["ok"])

        older_stop = self.submit(b, ts="2000000002.000001", text="hook stop")
        b.wait(older_stop)
        delayed_request = event(ts="2000000003.000000", text="hook delayed")
        delayed = b.request("POST", "/slack/run", delayed_request)
        self.assertFalse(delayed["pending"])
        self.assertEqual(b.wait(delayed["id"], "cancelled")["status"], "cancelled")
        self.assertEqual(b.request("POST", "/slack/run", delayed_request), delayed)
        self.assertFalse(b.request("POST", "/slack/claim", {"job": delayed["id"]})["claimed"])
        b.wait(newer_request)
