import argparse
import json
import os
from pathlib import Path
import plistlib
import shutil
import subprocess
import tempfile

from extension import prepare
from safari import APP, BUNDLE, NAME, TEAM
from safari.install import verify

SOURCE = Path(__file__).resolve().parent
GROUP = f"{TEAM}.{BUNDLE}"


def run(*args):
    subprocess.run(args, check=True)


def build(root, identity, release):
    extension = prepare(SOURCE.parent, root)
    manifest = extension / "manifest.json"
    config = json.loads(manifest.read_text())
    version = config["version"]
    del config["minimum_chrome_version"]
    config["background"] = {"page": "background.html"}
    config["permissions"] = ["nativeMessaging"]
    manifest.write_text(json.dumps(config, indent=2))
    shutil.copy(SOURCE / "background.html", extension)
    run("xcrun", "safari-web-extension-packager", extension, "--macos-only", "--swift",
        "--project-location", root, "--app-name", NAME, "--bundle-identifier", BUNDLE,
        "--no-prompt", "--no-open")
    project = root / NAME
    app = project / NAME
    plugin = project / f"{NAME} Extension"
    shutil.copy(SOURCE / "AppDelegate.swift", app)
    shutil.copy(SOURCE / "SafariWebExtensionHandler.swift", plugin)
    shutil.copy(SOURCE / "Main.html", app / "Resources/Base.lproj")
    shutil.copy(SOURCE / "Script.js", app / "Resources")
    for target in (app, plugin):
        info = target / "Info.plist"
        values = plistlib.loads(info.read_bytes())
        values["PairingGroup"] = GROUP
        info.write_bytes(plistlib.dumps(values))
    run("xcodebuild", "-quiet", "-project", project / f"{NAME}.xcodeproj", "-scheme", NAME,
        "-destination", "generic/platform=macOS", "-derivedDataPath", root / "build",
        f"MARKETING_VERSION={version}", f"CURRENT_PROJECT_VERSION={version}", "-configuration", "Release", "CODE_SIGNING_ALLOWED=NO",
        "MACOSX_DEPLOYMENT_TARGET=13.0", "ARCHS=arm64 x86_64", "ONLY_ACTIVE_ARCH=NO", "build")
    product = root / "build/Build/Products/Release" / APP.name
    entitlements = root / "sandbox.plist"
    entitlements.write_bytes(plistlib.dumps({
        "com.apple.security.app-sandbox": True,
        "com.apple.security.application-groups": [GROUP],
    }))
    for target in (product / f"Contents/PlugIns/{NAME} Extension.appex", product):
        run("codesign", "--force", "--options", "runtime", "--entitlements", entitlements,
            "--timestamp" if release else "--timestamp=none", "--sign", identity, target)
    if verify(product) != version:
        raise RuntimeError("Safari bundle version does not match the manifest.")
    return product, version


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("output", type=Path)
    parser.add_argument("--notary-profile")
    args = parser.parse_args()
    os.environ.setdefault("DEVELOPER_DIR", "/Applications/Xcode.app/Contents/Developer")
    args.output.mkdir(parents=True, exist_ok=True)
    release = args.notary_profile is not None
    identity = "Developer ID Application" if release else "Apple Development"
    with tempfile.TemporaryDirectory() as folder:
        product, version = build(Path(folder), identity, release)
        if not release:
            shutil.copytree(product, args.output / APP.name)
            return
        archive = Path(folder) / "submit.zip"
        run("ditto", "-c", "-k", "--keepParent", product, archive)
        run("xcrun", "notarytool", "submit", archive, "--keychain-profile", args.notary_profile, "--wait")
        run("xcrun", "stapler", "staple", product)
        run("xcrun", "stapler", "validate", product)
        verify(product, release=True)
        run("ditto", "-c", "-k", "--keepParent", product, args.output / "Agent-Bridge.zip")
        print(f"Release tag: agent-bridge-safari-v{version}")


if __name__ == "__main__":
    main()
