"""Session persistence and reply formatting."""

import json
from pathlib import Path
import sqlite3
import sys
import time
import tempfile
import unittest

from support import Backend, configuration, event


class StorageTests(unittest.TestCase):
    def test_pending_session_survives_shutdown_or_failure_and_resumes_in_its_project(self):
        for outcome in ('shutdown', 'failure'):
            with self.subTest(outcome=outcome), tempfile.TemporaryDirectory() as directory:
                home = Path(directory).resolve()
                project = home / 'project with spaces'
                project.mkdir()
                script = home / 'agent.py'
                script.write_text('''import json,os,sys,time
from pathlib import Path
root=Path(__file__).parent
prompt=sys.stdin.read()
session=sys.argv[1] if len(sys.argv)>1 else 'early-session'
print(json.dumps({'type':'session','session_id':session}),flush=True)
if len(sys.argv)==1:
 while not (root/'fail').exists(): time.sleep(.01)
 print(json.dumps({'error':{'code':'command_failed','provider':'Codex'}}))
 raise SystemExit(1)
(root/'resumed.json').write_text(json.dumps({'session':session,'cwd':os.getcwd(),'prompt':prompt}))
print(json.dumps({'session_id':session,'answer':'resumed','chat_url':'codex://threads/00000000-0000-4000-8000-000000000001'}))
''')
                config = configuration(home)
                args = [sys.executable, str(script)]
                config['commands']['hook'] = {'start': args, 'resume': args + ['{session_id}']}
                config['projects'] = {'demo': str(project)}
                backend = Backend(home, config)
                db = sqlite3.connect(home/'hooks/slack/sessions.sqlite3')
                try:
                    job = backend.request('POST', '/slack/run', event(text='hook inspect demo'))['jobs'][0]
                    end = time.monotonic() + 5
                    saved = None
                    while time.monotonic() < end:
                        saved = db.execute('select session,workspace,context_ts,answered from sessions').fetchone()
                        if saved: break
                        time.sleep(.01)
                    self.assertEqual(saved, ('early-session', str(project), '0', 0))
                    self.assertEqual(backend.request('GET', '/slack/jobs/'+job)['status'], 'running')
                    if outcome == 'failure':
                        (home/'fail').touch()
                        backend.wait(job, 'failed')
                    backend.stop()
                    backend.start()
                    context = [{'ts':'2000000001.000001','user':'UTEST','text':'unfinished context'}]
                    followup = backend.request('POST', '/slack/run', event(ts='2000000002.000001',messages=context))['jobs'][0]
                    answer = backend.wait(followup)['answer']
                    self.assertEqual(answer, '> [Codex ↗](codex://threads/00000000-0000-4000-8000-000000000001)\n>\n> resumed')
                    resumed = json.loads((home/'resumed.json').read_text())
                    self.assertEqual(resumed['session'], 'early-session')
                    self.assertEqual(resumed['cwd'], str(project))
                    self.assertIn('unfinished context', resumed['prompt'])
                    self.assertEqual(db.execute('select context_ts,answered from sessions').fetchone(), ('2000000002.000001', 1))
                finally:
                    backend.stop()
                    db.close()

    def test_chat_footer_rejects_unsafe_urls(self):
        for url in ('javascript://example', 'https://example.test/) [injected](https://other.test'):
            with self.subTest(url=url), tempfile.TemporaryDirectory() as directory:
                home = Path(directory).resolve()
                output = {"session_id": "synthetic-session", "answer": "answer", "chat_url": url}
                config = configuration(home, script=f'import sys;sys.stdin.read();print({json.dumps(output)!r})')
                backend = Backend(home, config)
                try:
                    job = backend.request("POST", "/slack/run", event())["jobs"][0]
                    self.assertEqual(backend.wait(job, "failed")["error"]["code"], "invalid_response")
                finally:
                    backend.stop()

    def test_codex_link_starts_every_reply_even_with_queued_requests_and_project_change(self):
        with tempfile.TemporaryDirectory() as directory:
            home = Path(directory).resolve()
            project = home / "project with spaces"
            project.mkdir()
            config = configuration(home, script='import json,sys;sys.stdin.read();print(json.dumps({"session_id":"synthetic-session","answer":("x"*2999+"\\n")*4,"chat_url":"codex://threads/00000000-0000-4000-8000-000000000001"}))')
            config["projects"] = {"demo": str(project)}
            backend = Backend(home, config)
            try:
                first = backend.request("POST", "/slack/run", event())["jobs"][0]
                second = backend.request("POST", "/slack/run", event(ts="2000000002.000001"))["jobs"][0]
                reply = backend.wait(first)["answer"]
                self.assertEqual(len(reply), 12000)
                self.assertTrue(reply.startswith("> [Codex ↗](codex://threads/00000000-0000-4000-8000-000000000001)\n>\n> "))
                self.assertTrue(all(line.startswith('>') for line in reply.splitlines()))
                self.assertEqual(backend.wait(second)["answer"], reply)
                changed = backend.request("POST", "/slack/run", event(ts="2000000003.000001", text="hook demo"))["jobs"][0]
                self.assertEqual(backend.wait(changed)["answer"], reply)
            finally:
                backend.stop()
