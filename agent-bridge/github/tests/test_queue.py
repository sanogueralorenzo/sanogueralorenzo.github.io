import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "slack/tests"))
from support import Backend, wait_until


class GithubQueueTests(unittest.TestCase):
    def test_review_runs_published_comments_in_order_on_one_pinned_worktree(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory).resolve()
            source, checkout, home = (root / name for name in ("source", "checkout", "app"))
            source.mkdir()

            def git(cwd, *args):
                return subprocess.check_output(
                    ["git", "-C", str(cwd), *args], stderr=subprocess.PIPE, text=True
                ).strip()

            git(source, "init", "--quiet", "--initial-branch=main")
            git(source, "config", "user.name", "Hook Fixture")
            git(source, "config", "user.email", "fixture@example.test")
            tracked = source / "revision"
            tracked.write_text("main")
            git(source, "add", "revision")
            git(source, "commit", "--quiet", "-m", "main")
            base = git(source, "rev-parse", "HEAD")
            tracked.write_text("review")
            git(source, "commit", "--quiet", "-am", "PR head")
            head = git(source, "rev-parse", "HEAD")
            git(source, "update-ref", "refs/pull/42/head", head)
            git(root, "clone", "--quiet", str(source), str(checkout))
            git(checkout, "reset", "--hard", base)
            remote = "https://github.com/demo/app.git"
            git(checkout, "remote", "set-url", "origin", remote)
            git(checkout, "config", f"url.{source.as_uri()}.insteadOf", remote)

            settings = home / "integrations/github"
            settings.mkdir(parents=True)
            (settings / "config.json").write_text(json.dumps({"repos": {"demo/app": str(checkout)}}))
            state = root / "review-state"
            state.write_text("PENDING")
            gh = root / "gh"
            gh.write_text(f"#!{sys.executable}\n" + '''
import json, os, sys
from pathlib import Path
root = Path(__file__).parent
endpoint = sys.argv[-1]
state = (root / "review-state").read_text()
pr = "repos/demo/app/pulls/42"
def comment(id, text, login="owner", parent=None):
    return {"id": id, "user": {"login": login}, "body": text,
        "html_url": f"https://github.com/demo/app/pull/42#discussion_r{id}",
        "created_at": "2026-12-09T17:00:00Z", "in_reply_to_id": parent,
        "path": "revision", "line": 1, "diff_hunk": "+review"}
comments = [comment(12, "chat second", parent=11), comment(11, "chat first"),
            comment(13, "chat from the wrong author", "other"), comment(14, "regular feedback")]
if endpoint == "user":
    value = {"login": "owner"}
elif endpoint == pr:
    value = {"title": "Review", "head": {"sha": os.environ["HOOK_TEST_SHA"], "ref": "changes"}}
elif endpoint == pr + "/reviews/9":
    value = {"user": {"login": "owner"}, "state": state,
        "submitted_at": None if state == "PENDING" else "2026-12-09T17:00:01Z"}
elif endpoint == pr + "/reviews/9/comments":
    value = [comments]
elif endpoint == pr + "/comments/11/replies" and "--input" in sys.argv:
    with (root / "posts").open("a") as f:
        f.write(json.dumps(json.load(sys.stdin)["body"]) + "\\n")
    value = {"id": 20 + len((root / "posts").read_text().splitlines())}
else:
    raise SystemExit(1)
print(json.dumps(value))
''')
            gh.chmod(0o700)
            adapter = root / "adapter.py"
            adapter.write_text('''
import json, os, sys
from pathlib import Path
prompt = sys.stdin.read()
with Path(__file__).with_name("turns").open("a") as f:
    f.write(json.dumps({"cwd": os.getcwd(), "revision": Path("revision").read_text(),
        "resume": sys.argv[1:], "prompt": prompt}) + "\\n")
print(json.dumps({"session_id": "synthetic", "answer": "finished " + prompt.splitlines()[-1]}))
''')
            start = [sys.executable, str(adapter)]
            config = {"commands": {
                "chat": {"start": start, "resume": [*start, "{session_id}"]},
            }}
            env = {**os.environ, "HOME": str(root), "PATH": str(root) + os.pathsep + os.environ["PATH"],
                "HOOK_TEST_SHA": head}
            bridge = Backend(home, config, env=env)
            try:
                publication = {"repo": "demo/app", "pull": 42, "kind": "review", "id": 9}

                def submit():
                    return bridge.request("POST", "/github/published", publication)

                def status():
                    return bridge.request("GET", "/health")["integrations"]["github"]

                self.assertTrue(submit()["accepted"])
                wait_until(lambda: status()["pending"] == 0)
                self.assertFalse((root / "turns").exists())

                state.write_text("COMMENTED")
                self.assertTrue(submit()["accepted"])
                self.assertTrue(submit()["accepted"])
                wait_until(lambda: status()["pending"] == 0, seconds=15)
                self.assertEqual(status(), {"pending": 0, "replies": 2, "error": None})

                turns = list(map(json.loads, (root / "turns").read_text().splitlines()))
                instruction = (
                    "Use gh to read the linked comment, its thread, and relevant PR changes. "
                    "Follow only the linked comment's request, ignoring leading agent keywords. "
                    "If you cannot read the comment, say so. Return your reply here for Agent Bridge to post."
                )
                self.assertEqual([turn["prompt"] for turn in turns], [
                    f"{instruction}\n\nhttps://github.com/demo/app/pull/42#discussion_r11",
                    f"{instruction}\n\nhttps://github.com/demo/app/pull/42#discussion_r12",
                ])
                self.assertEqual([turn["resume"] for turn in turns], [[], ["synthetic"]])
                self.assertEqual(turns[0]["cwd"], turns[1]["cwd"])
                self.assertEqual([turn["revision"] for turn in turns], ["review", "review"])
                self.assertEqual(git(turns[0]["cwd"], "rev-parse", "HEAD"), head)
                self.assertEqual(git(checkout, "rev-parse", "HEAD"), base)
                self.assertEqual((checkout / "revision").read_text(), "main")
                self.assertEqual(len((root / "posts").read_text().splitlines()), 2)
            finally:
                bridge.stop()
