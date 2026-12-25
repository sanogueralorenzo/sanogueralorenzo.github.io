from extension import prepare
from build import build
from service import stop
from configuration import configure


def setup(home, checkout, workspace):
    stop(home)
    binary = build(home, checkout)
    keywords = configure(home, checkout, workspace, binary)
    extension = prepare(checkout, home)
    print("Agent integrations are set up and stopped. Keywords: " + " / ".join(keywords))
    print(f"Configuration: {home / 'config.json'}")
    print(f"Extension folder: {extension}")
    print("Load this folder unpacked in Chrome or Edge (Developer mode → Load unpacked).")
    print("Open the extension popup within ten minutes of starting to pair automatically.")
    print("Keep Developer mode enabled. Future updates reload automatically.")
    print(f"Start when ready: agent integrations start")
    print(f"Check integration status: agent integrations status")
