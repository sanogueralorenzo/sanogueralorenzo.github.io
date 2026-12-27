"""Slack listener recovery and bridge restarts."""

from contextlib import closing
import json
from pathlib import Path
import sqlite3
import subprocess
import sys
import tempfile
import time
import unittest

from support import Backend, bridge_binary, configuration, dead, event, wait_until


class RecoveryTests(unittest.TestCase):
    def test_restart_discards_requests_and_answers_but_resumes_the_session(self):
        with tempfile.TemporaryDirectory() as directory:
            home = Path(directory).resolve()
            project = home / 'original project'
            project.mkdir()
            script = home / 'agent.py'
            script.write_text('''import json,os,subprocess,sys,time
from pathlib import Path
root=Path(__file__).parent
prompt=sys.stdin.read()
session=sys.argv[1] if len(sys.argv)>1 else 'original-session'
print(json.dumps({'type':'session','session_id':session}),flush=True)
with (root/'runs.jsonl').open('a') as log:
 log.write(json.dumps({'cwd':os.getcwd(),'session':session,'prompt':prompt,'resumed':len(sys.argv)>1})+'\\n')
if prompt.endswith('hold'):
 child=subprocess.Popen([sys.executable,'-c','import time;time.sleep(30)'])
 (root/'pids.json').write_text(json.dumps([os.getpid(),child.pid]))
 while True: time.sleep(.1)
print(json.dumps({'session_id':session,'answer':'completed'}))
''')
            args = [sys.executable, str(script)]
            config = configuration(home)
            config['commands']['hook'] = {'start':args, 'resume':args+['{session_id}']}
            config['projects'] = {'demo':str(project)}
            backend = Backend(home, config)
            try:
                ready = backend.request('POST', '/slack/run', event(text='hook demo ready'))['jobs'][0]
                backend.wait(ready)
                first = event(channel='CSECOND', ts='2000000002.000001', thread_ts='2000000002.000001', text='hook demo hold')
                running = backend.request('POST', '/slack/run', first)['jobs'][0]
                backend.wait(running, 'running')
                with closing(sqlite3.connect(home/'integrations/slack/sessions.sqlite3')) as db:
                    end = time.monotonic()+5
                    while db.execute("SELECT session FROM sessions WHERE json_extract(thread,'$[2]')='CSECOND'").fetchone() is None:
                        self.assertLess(time.monotonic(), end)
                        time.sleep(.01)
                    self.assertCountEqual(db.execute("SELECT name FROM sqlite_schema WHERE type='table'").fetchall(), [('sessions',), ('request_prefixes',)])
                queued = backend.request('POST', '/slack/run', event(channel='CSECOND', ts='2000000003.000001', thread_ts=first['thread_ts'], text='hook queued'))['jobs'][0]
                self.assertEqual(backend.request('GET', '/slack/jobs/'+queued)['status'], 'queued')
                scope = {'team':'ETEST','user':'UTEST'}
                recovered = backend.request('POST', '/slack/recover', scope)['requests']
                self.assertEqual([item['id'] for item in recovered], [ready,running,queued])
                self.assertEqual(set(recovered[0]['event']), {'channel','ts','thread_ts'})
                for other in [dict(scope,team='EOTHER'),dict(scope,user='UOTHER')]:
                    self.assertEqual(backend.request('POST', '/slack/recover', other), {'requests':[]})
                with self.assertRaises(ValueError):
                    backend.request('POST', '/slack/recover', dict(scope,token='synthetic-secret'))
                pids_file = home/'pids.json'
                wait_until(pids_file.exists)
                pids = json.loads(pids_file.read_text())
                backend.stop()
                wait_until(lambda: all(dead(pid) for pid in pids))
                backend.start()
                self.assertEqual(backend.request('POST', '/slack/recover', scope), {'requests':[]})
                for job in (ready, running, queued):
                    with self.assertRaises(ValueError):
                        backend.request('GET', '/slack/jobs/'+job)
                followup = backend.request('POST', '/slack/run', event(channel='CSECOND', ts='2000000004.000001', thread_ts=first['thread_ts'], text='hook continue'))['jobs'][0]
                self.assertEqual(backend.wait(followup)['answer'], 'completed')
                runs = [json.loads(line) for line in (home/'runs.jsonl').read_text().splitlines()]
                self.assertEqual(len(runs), 3)
                self.assertEqual((runs[-1]['resumed'], runs[-1]['session'], runs[-1]['cwd']), (True,'original-session',str(project)))
                self.assertTrue(runs[-1]['prompt'].endswith('continue'))
            finally:
                backend.stop()

    def test_second_bridge_cannot_recover_work_owned_by_a_running_bridge(self):
        with tempfile.TemporaryDirectory() as directory:
            home = Path(directory).resolve()
            backend = Backend(home, configuration(home, 'import time;time.sleep(30)'))
            try:
                job = backend.request('POST', '/slack/run', event())['jobs'][0]
                backend.wait(job, 'running')
                second = subprocess.run([str(bridge_binary()),'serve','--home',str(home),'--port','0'], capture_output=True, text=True, timeout=5)
                self.assertNotEqual(second.returncode, 0)
                self.assertIn('already running', second.stderr)
                self.assertEqual(backend.request('GET', '/slack/jobs/'+job)['status'], 'running')
            finally:
                backend.stop()

    def test_reply_receipts_keep_their_session_and_unknown_sends_are_not_replayed(self):
        with tempfile.TemporaryDirectory() as directory:
            home = Path(directory).resolve()
            one, two = home/'one', home/'two'
            one.mkdir(); two.mkdir()
            config = configuration(home, 'import json,os;from pathlib import Path;print(json.dumps({"session_id":Path.cwd().name,"answer":"completed"}))')
            config['projects'] = {'one':str(one),'two':str(two)}
            claude = home/'claude.py'
            claude.write_text('''import json,sys,time
from pathlib import Path
prompt=sys.stdin.read()
release=Path(__file__).with_name('release')
while not release.exists():
 time.sleep(.01)
print(json.dumps({'session_id':'claude-session','answer':Path.cwd().name+' '+prompt.splitlines()[-1]}))
''')
            config['commands']['claude'] = {'start':[sys.executable,str(claude)],'resume':[sys.executable,str(claude),'{session_id}']}
            backend = Backend(home, config)
            try:
                first = backend.request('POST', '/slack/run', event(text='hook one first'))['jobs'][0]
                backend.wait(first)
                second = backend.request('POST', '/slack/run', event(ts='2000000002.000001',text='hook two second'))['jobs'][0]
                backend.wait(second)
                self.assertTrue(backend.request('POST', '/slack/claim', {'job':first})['claimed'])
                scope = {'team':'ETEST','user':'UTEST'}
                self.assertFalse(backend.request('POST', '/slack/claim', {'job':first})['claimed'])
                self.assertEqual([item['id'] for item in backend.request('POST','/slack/recover',scope)['requests']], [first,second])
                backend.process.kill()
                backend.stop()
                backend.start()
                self.assertEqual(backend.request('POST','/slack/recover',scope)['requests'], [])
                self.assertFalse(backend.request('POST', '/slack/delivered', {'job':first,'ts':'2000000003.000001'})['ok'])
                pair_event = event(ts='2000000005.000001', text='claude hook one compare')
                pair = backend.request('POST', '/slack/run', pair_event)
                claude_job, codex_job = pair['jobs']
                backend.wait(claude_job, 'running')
                self.assertEqual(backend.wait(codex_job)['answer'], 'completed')
                self.assertFalse(backend.request('POST', '/slack/cleaned', {'submission':pair['id']})['ok'])
                self.assertTrue(backend.request('POST', '/slack/claim', {'job':codex_job})['claimed'])
                self.assertTrue(backend.request('POST', '/slack/delivered', {'job':codex_job,'ts':'2000000006.000001'})['ok'])
                self.assertEqual(backend.request('POST', '/slack/recover', scope)['requests'], [pair])
                self.assertEqual(backend.request('POST', '/slack/run', pair_event), pair)
                self.assertFalse(backend.request('POST', '/slack/claim', {'job':codex_job})['claimed'])
                (home/'release').touch()
                self.assertEqual(backend.wait(claude_job)['answer'], 'one compare')
                self.assertTrue(backend.request('POST', '/slack/claim', {'job':claude_job})['claimed'])
                self.assertTrue(backend.request('POST', '/slack/delivered', {'job':claude_job,'ts':'2000000007.000001'})['ok'])
                self.assertEqual(backend.request('POST', '/slack/recover', scope)['requests'], [pair])
                self.assertTrue(backend.request('POST', '/slack/cleaned', {'submission':pair['id']})['ok'])
                self.assertEqual(backend.request('POST', '/slack/recover', scope)['requests'], [])
                self.assertEqual(backend.request('POST', '/slack/run', pair_event), dict(pair, pending=False))
                reverse_event = event(ts='2000000008.000001', text='hook claude compare again')
                reverse = backend.request('POST', '/slack/run', reverse_event)
                self.assertEqual(backend.wait(reverse['jobs'][0])['answer'], 'completed')
                self.assertEqual(backend.wait(reverse['jobs'][1])['answer'], 'one compare again')
                stop = backend.request('POST', '/slack/run', event(ts='2000000009.000001', text='hook stop'))['jobs'][0]
                backend.wait(stop)
                self.assertEqual(backend.wait(reverse['jobs'][0], 'cancelled')['status'], 'cancelled')
                self.assertFalse(backend.request('POST', '/slack/cleaned', {'submission':reverse['id']})['ok'])
                self.assertTrue(backend.request('POST', '/slack/claim', {'job':reverse['jobs'][1]})['claimed'])
                self.assertTrue(backend.request('POST', '/slack/delivered', {'job':reverse['jobs'][1],'ts':'2000000010.000001'})['ok'])
                self.assertTrue(backend.request('POST', '/slack/cleaned', {'submission':reverse['id']})['ok'])
                self.assertEqual([item['id'] for item in backend.request('POST', '/slack/recover', scope)['requests']], [stop])
            finally:
                backend.stop()
