import json
import plistlib
import subprocess
import sys
import tempfile
from pathlib import Path

from safari import APP, BUNDLE, TEAM

RELEASES = "https://github.com/sanogueralorenzo/sanogueralorenzo.github.io/releases/download"


def verify(app, release=False):
    if app.is_symlink():
        raise ValueError(f"Expected an application bundle at {app}")
    requirement = f'identifier "{BUNDLE}" and anchor apple generic and certificate leaf[subject.OU] = "{TEAM}"'
    if release:
        requirement += " and certificate leaf[field.1.2.840.113635.100.6.1.13] exists"
    subprocess.run(["/usr/bin/codesign", "--verify", "--strict", "--deep", "-R=" + requirement, app], check=True)
    if release:
        subprocess.run(["/usr/sbin/spctl", "--assess", "--type", "execute", app], check=True)
    info = plistlib.loads((app / "Contents/Info.plist").read_bytes())
    return info["CFBundleShortVersionString"]


def install(checkout):
    if sys.platform != "darwin":
        raise ValueError("Safari requires macOS.")
    version = json.loads((checkout / "manifest.json").read_text())["version"]
    if APP.exists() and verify(APP) == version:
        return
    APP.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=APP.parent) as folder:
        stage = Path(folder)
        archive = stage / "Agent-Bridge.zip"
        url = f"{RELEASES}/agent-bridge-safari-v{version}/{archive.name}"
        result = subprocess.run([
            "/usr/bin/curl", "--fail", "--silent", "--show-error", "--location",
            "--proto", "=https", "--max-time", "120", "--output", archive, url,
        ])
        if result.returncode:
            raise RuntimeError(f"Could not download the signed Safari app for v{version}. Check {url}")
        subprocess.run(["/usr/bin/ditto", "-x", "-k", archive, stage], check=True)
        candidate = stage / APP.name
        if verify(candidate, release=True) != version:
            raise RuntimeError("Unexpected Safari application version or bundle.")
        previous = stage / "previous.app"
        if APP.exists():
            APP.rename(previous)
        try:
            candidate.rename(APP)
        except OSError:
            if previous.exists():
                previous.rename(APP)
            raise


def pair(home):
    if not APP.exists():
        return
    try:
        verify(APP)
        with (home / "webkit-bridge-pairing.json").open("rb") as code:
            subprocess.run([APP / "Contents/MacOS" / APP.stem, "--pair"], stdin=code, check=True, timeout=5)
    except (OSError, ValueError, KeyError, subprocess.SubprocessError) as error:
        print(f"Safari pairing unavailable. Check {APP.name} and restart the bridge. {error}", file=sys.stderr)
