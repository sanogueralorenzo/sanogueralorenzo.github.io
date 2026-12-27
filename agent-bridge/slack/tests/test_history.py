"""Incremental history must agree with the native session selected for execution."""

import json
from pathlib import Path
import sys
import tempfile
import time
import unittest

from support import Backend, configuration, event


class HistoryTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(prefix='agent-bridge-history-')
        self.home = Path(self.temp.name).resolve()
        self.one, self.two = self.home/'one', self.home/'two'
        self.one.mkdir(); self.two.mkdir()
        script = self.home/'agent.py'
        script.write_text('''import json,os,sys,time,uuid
from pathlib import Path
root=Path(__file__).parent
provider=sys.argv[1]
prompt=sys.stdin.read()
session=sys.argv[2] if len(sys.argv)>2 else str(uuid.uuid4())
if provider=='codex': print(json.dumps({'type':'session','session_id':session}),flush=True)
with (root/'runs.jsonl').open('a') as log:
 log.write(json.dumps({'provider':provider,'mode':'resume' if len(sys.argv)>2 else 'start','session':session,'cwd':os.getcwd(),'prompt':prompt})+'\\n')
if prompt.endswith('hold'):
 while not (root/'release').exists(): time.sleep(.01)
if prompt.endswith('fail'):
 print(json.dumps({'error':{'code':'command_failed'}}));raise SystemExit(1)
url=f'codex://threads/{session}' if provider=='codex' else f'claude://resume?session={session}'
print(json.dumps({'session_id':session,'answer':'answer','chat_url':url}))
''')
        config = configuration(self.home)
        for keyword, provider in [('hook','codex'),('alias','codex'),('claude','claude')]:
            args = [sys.executable,str(script),provider]
            config['commands'][keyword] = {'start':args,'resume':args+['{session_id}']}
        config['projects'] = {'one':str(self.one),'two':str(self.two)}
        self.backend = Backend(self.home, config)

    def tearDown(self):
        (self.home/'release').touch()
        self.backend.stop()
        self.temp.cleanup()

    def submit(self, text='hook next', ts='2000000002.000001', **extra):
        return self.backend.request('POST','/slack/run',event(text=text,ts=ts,**extra))['jobs'][0]

    def history(self, text='hook next', ts='2000000002.000001', **extra):
        return self.backend.request('POST','/slack/history',event(text=text,ts=ts,**extra))['after']

    def seed(self):
        job = self.submit('hook one first','2000000001.000001')
        self.backend.wait(job)
        return job

    def runs(self):
        return [json.loads(line) for line in (self.home/'runs.jsonl').read_text().splitlines()]

    def test_checkpoint_requires_same_command_and_project_and_only_advances_on_success(self):
        self.assertIsNone(self.history('hook one next'))
        self.seed()
        self.assertEqual(
            self.runs()[0]['prompt'],
            'You’re replying in a Slack thread. Answer the latest request. Use any quoted messages as background. '
            'Reply in concise Markdown, up to 12,000 characters.\n\nRequest:\nfirst',
        )
        self.assertEqual(self.history(), '2000000001.000001')
        self.assertEqual(self.history('alias next'), '2000000001.000001')
        self.assertIsNone(self.history('claude next'))
        self.assertIsNone(self.history('hook two next'))
        self.assertIsNone(self.history('hook one next',channel='COTHER'))
        self.assertIsNone(self.history('hook one next',thread_ts='2000000002.000001'))
        self.backend.wait(self.submit('hook fail'), 'failed')
        self.assertEqual(self.runs()[-1]['prompt'], 'fail')
        self.assertEqual(self.history(ts='2000000003.000001'), '2000000001.000001')
        for text in ['hook two next','claude next']:
            with self.subTest(text=text):
                self.assertIsNone(self.history(text,'2000000003.000001'))

    def test_switching_provider_and_project_resumes_the_matching_session(self):
        codex = self.seed()
        original = self.runs()[0]['session']
        codex_ts = '2000000001.500001'
        self.assertTrue(self.backend.request('POST', '/slack/claim', {'job':codex})['claimed'])
        self.assertTrue(self.backend.request('POST', '/slack/delivered', {'job':codex,'ts':codex_ts})['ok'])
        messages = [
            {'ts':'2000000000.000001','user':'UOTHER','text':'Earlier discussion'},
            {'ts':codex_ts,'user':'UTEST','text':f'> <codex://threads/{original}|Codex :arrow_upper_right:>\n>\n> Codex reply'},
        ]
        self.assertIsNone(self.history('claude change'))
        claude = self.submit('claude change', messages=messages)
        claude_reply = self.backend.wait(claude)
        assistant = self.runs()[-1]
        self.assertEqual(
            claude_reply['answer'],
            f"> [Claude ↗](claude://resume?session={assistant['session']})\n>\n> answer",
        )
        self.assertEqual((assistant['provider'], assistant['mode'], assistant['cwd']), ('claude', 'start', str(self.one)))
        self.assertIn('> UOTHER: Earlier discussion', assistant['prompt'])
        self.assertIn('> Codex: Codex reply', assistant['prompt'])
        self.assertNotIn(original, assistant['prompt'])
        reply_ts = '2000000002.500001'
        self.assertTrue(self.backend.request('POST', '/slack/claim', {'job':claude})['claimed'])
        self.assertTrue(self.backend.request('POST', '/slack/delivered', {'job':claude,'ts':reply_ts})['ok'])
        messages.extend([
            {'ts':'2000000002.000001','user':'UTEST','text':'claude change'},
            {'ts':'2000000002.200001','user':'UPRIYA','text':'A second opinion'},
            {'ts':'2000000002.300001','user':'UUNKNOWN','text':'Another opinion'},
            {'ts':reply_ts,'user':'UTEST','text':f"> <claude://resume?session={assistant['session']}|Claude :arrow_upper_right:>\n>\n> Claude reply\n> Continued"},
        ])
        self.backend.stop()
        self.backend.start()

        after = self.history('hook back','2000000003.000001')
        self.assertEqual(after, '2000000001.000001')
        self.backend.wait(self.submit('hook what do you think of <@UPRIYA>?','2000000003.000001',messages=messages,history_after=after))
        run = self.runs()[-1]
        self.assertEqual((run['mode'], run['session']), ('resume', original))
        self.assertEqual(
            run['prompt'],
            'Slack thread context:\n> User: claude change\n> UPRIYA: A second opinion\n> UUNKNOWN: Another opinion\n> Claude: Claude reply\n> Continued\n\nRequest:\nwhat do you think of <@UPRIYA>?',
        )

        self.assertIsNone(self.history('hook two change','2000000004.000001'))
        self.backend.wait(self.submit('hook two change','2000000004.000001',messages=messages))
        other = self.runs()[-1]
        self.assertEqual((other['mode'], other['cwd']), ('start', str(self.two)))
        self.assertNotEqual(other['session'], original)
        self.assertIn('Earlier discussion', other['prompt'])
        self.assertEqual(self.history('hook one back','2000000005.000001'), '2000000003.000001')
        self.backend.wait(self.submit('hook one back','2000000005.000001'))
        self.assertEqual(self.runs()[-1]['session'], original)
        self.assertEqual(self.runs()[-1]['prompt'], 'back')
        self.assertEqual(self.history('claude back','2000000006.000001'), '2000000002.000001')
        self.backend.wait(self.submit('claude back','2000000006.000001',messages=messages))
        self.assertEqual(self.runs()[-1]['session'], assistant['session'])
        self.assertEqual(
            self.runs()[-1]['prompt'],
            'Slack thread context:\n> UPRIYA: A second opinion\n> UUNKNOWN: Another opinion\n\nRequest:\nback',
        )

    def test_queued_project_switch_only_invalidates_the_implicit_checkpoint(self):
        self.seed()
        held = self.submit('hook hold')
        self.backend.wait(held,'running')
        end = time.monotonic()+5
        while len(self.runs()) < 2:
            self.assertLess(time.monotonic(),end)
            time.sleep(.01)
        self.assertEqual(self.history(ts='2000000004.000001'), '2000000001.000001')
        changed = self.submit('hook two change','2000000003.000001')
        self.assertEqual(self.backend.request('GET','/slack/jobs/'+changed)['status'], 'queued')
        self.assertIsNone(self.history('hook next','2000000004.000001'))
        after = self.history('hook one next','2000000004.000001')
        self.assertEqual(after, '2000000001.000001')
        messages = [{'ts':'2000000003.500001','user':'UOTHER','text':'Fresh discussion'}]
        followup = self.submit('hook one next','2000000004.000001',messages=messages,history_after=after)
        marker = self.home / 'must-not-exist'
        for scope in ({'channel': 'COTHER'}, {'user': 'UOTHER'}, {'team': 'EOTHER'}):
            with self.subTest(scope=scope):
                self.backend.wait(self.submit(f'hook one $(touch {marker})', **scope))
                self.assertEqual(self.runs()[-1]['mode'], 'start')
                self.assertIn(f'$(touch {marker})', self.runs()[-1]['prompt'])
        self.assertFalse(marker.exists())
        self.assertEqual(self.backend.request('GET','/slack/jobs/'+followup)['status'], 'queued')
        (self.home/'release').touch()
        for job in [held,changed,followup]: self.backend.wait(job)
        self.assertEqual(self.runs()[-1]['mode'], 'resume')
        self.assertEqual(self.runs()[-1]['session'], self.runs()[0]['session'])
        self.assertIn('Fresh discussion', self.runs()[-1]['prompt'])

    def test_route_change_during_fetch_rejects_partial_context_before_starting_an_agent(self):
        self.seed()
        stale = self.history('hook next','2000000003.000001')
        self.backend.wait(self.submit('hook two fail'), 'failed')
        count = len(self.runs())
        failed = self.submit('hook next','2000000003.000001',history_after=stale)
        self.assertEqual(self.backend.wait(failed,'failed')['error']['code'], 'context_changed')
        self.assertEqual(len(self.runs()), count)
        self.assertIsNone(self.history('hook retry','2000000004.000001'))
        self.assertEqual(self.history('hook one retry','2000000004.000001'), '2000000001.000001')

    def test_out_of_order_request_does_not_move_the_completed_checkpoint_backwards(self):
        self.seed()
        self.backend.wait(self.submit('hook newer','2000000003.000001'))
        self.backend.wait(self.submit('hook older','2000000002.000001',history_after='2000000003.000001'))
        self.assertEqual(self.history(ts='2000000004.000001'), '2000000003.000001')
