"""Build the unpacked extension in private application data, outside the checkout."""

import hashlib
import json
import os
from pathlib import Path
import tempfile


def package(checkout):
    files = {}
    for name in (
        "manifest.json", "background.mjs", "bridge.mjs", "updates.mjs", "popup",
        "slack/extension", "slack/listener.js", "github/extension",
    ):
        source = checkout / name
        for path in source.rglob("*") if source.is_dir() else [source]:
            if not path.is_dir() and not path.name.startswith("."):
                files[path.relative_to(checkout).as_posix()] = path.read_bytes()
    digest = hashlib.sha256()
    for name, data in sorted(files.items()):
        digest.update(name.encode() + b"\0" + hashlib.sha256(data).digest())
    manifest = json.loads(files["manifest.json"])
    manifest["version_name"] = f"{manifest['version']} ({digest.hexdigest()})"
    files["manifest.json"] = json.dumps(manifest, indent=2).encode()
    return files


def prepare(checkout, data):
    target = data / "extension"
    if target.resolve().is_relative_to(checkout.parents[2].resolve()):
        raise ValueError("Keep the generated extension outside the public repository")
    data.mkdir(parents=True, exist_ok=True, mode=0o700)
    data.chmod(0o700)
    files = package(checkout)
    installed = {
        path.relative_to(target).as_posix(): path.read_bytes()
        for path in target.rglob("*")
        if path.is_file() and path != target / "bridge-pairing.json"
    }
    changed = [name for name in files if installed.get(name) != files[name]]
    changed.sort(key=lambda name: name == "manifest.json")
    if changed:
        with tempfile.TemporaryDirectory(dir=data) as folder:
            for name in changed:
                staged = Path(folder) / name
                staged.parent.mkdir(parents=True, exist_ok=True)
                staged.write_bytes(files[name])
                staged.chmod(0o600)
            for name in changed:
                path = target / name
                path.parent.mkdir(parents=True, exist_ok=True, mode=0o700)
                os.replace(Path(folder) / name, path)
    for name in installed.keys() - files.keys():
        (target / name).unlink()
    return target
