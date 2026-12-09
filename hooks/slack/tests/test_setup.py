import contextlib
import io
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
from installation import setup as setup_hooks, launcher
from slack.setup import configure
from support import bridge_binary


class SetupTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name).resolve()
        self.home = self.root / "app"
        self.folder = self.home / "hooks/slack"
        self.path = self.folder / "config.json"
        self.checkout = Path(__file__).resolve().parents[2]
        self.binary = bridge_binary()

    def tearDown(self):
        self.temp.cleanup()

    def configure(self):
        with patch("slack.setup.shutil.which", return_value=sys.executable):
            return configure(self.home, self.checkout / "slack", self.root, self.binary)

    def test_install_and_update_prepare_the_extension_and_preserve_state(self):
        with (
            patch("slack.setup.shutil.which", return_value=sys.executable),
            patch("installation.build", return_value=self.binary),
            patch("installation.launcher", return_value=self.root / "browser-hooks"),
            patch("installation.stop"),
            contextlib.redirect_stdout(io.StringIO()),
        ):
            setup_hooks(self.home, self.checkout, self.root)
        extension = self.home / "extension"
        manifest = json.loads((extension / "manifest.json").read_text())
        popup = extension / manifest["action"]["default_popup"]
        for file in (popup.name, "popup.mjs", "style.css", "icon.png"):
            self.assertTrue((popup.parent / file).is_file())
        self.assertFalse((extension / "slack/tests").exists())

        config = json.loads(self.path.read_text())
        self.assertEqual(set(config["commands"]), {"chat", "claude"})
        self.assertEqual(self.path.stat().st_mode & 0o777, 0o600)
        config["commands"]["custom"] = config["commands"].pop("chat")
        config["projects"] = {"demo": str(self.root)}
        self.path.write_text(json.dumps(config))
        files = {
            "config.json": self.path.read_bytes(),
            "sessions.sqlite3": b"existing database bytes",
        }
        pairing = self.home / "pairing.json"
        pairing.write_bytes(b"synthetic-saved-key")
        for name, data in files.items():
            (self.folder / name).write_bytes(data)
        with (
            patch("installation.build", return_value=self.binary),
            patch("installation.launcher", return_value=self.root / "browser-hooks"),
            patch("installation.stop") as stop,
            patch("service.start") as start,
            contextlib.redirect_stdout(io.StringIO()),
        ):
            setup_hooks(self.home, self.checkout, self.root)
        stop.assert_called_once_with(self.home)
        start.assert_not_called()
        self.assertEqual(pairing.read_bytes(), b"synthetic-saved-key")
        for name, data in files.items():
            self.assertEqual((self.folder / name).read_bytes(), data)

    def test_launcher_reports_status_for_its_home_from_another_directory(self):
        self.configure()
        binary = self.home / "bin/browser-hooks-bridge"
        binary.parent.mkdir()
        binary.symlink_to(self.binary)
        with patch("installation.Path.home", return_value=self.root / "home with spaces"):
            executable = launcher(self.home, self.checkout)
        result = subprocess.run(
            [str(executable), "status"], cwd=self.root, capture_output=True, text=True
        )
        self.assertEqual(result.returncode, 1, result.stderr)
        self.assertIn("stopped; run browser-hooks start", result.stdout)
        self.assertIn(str(self.path), result.stdout)
        self.assertFalse((self.folder / "sessions.sqlite3").exists())

        self.path.write_text("{broken")
        result = subprocess.run(
            [str(executable), "status"], cwd=self.root, capture_output=True, text=True
        )
        self.assertEqual(result.returncode, 1)
        self.assertIn("stopped; run browser-hooks start", result.stdout)
        self.assertIn("Invalid configuration JSON", result.stderr)


if __name__ == "__main__":
    unittest.main()
