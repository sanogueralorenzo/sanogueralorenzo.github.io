import shutil

from configuration import validate
from service import health, running


def report_config(home):
    binary = home / "bin/agent-bridge"
    if not binary.is_file():
        raise ValueError("Rust bridge is missing. Run agent-bridge setup.")
    path = home / "config.json"
    if not path.is_file():
        raise ValueError("Agent Bridge is not configured. Run agent-bridge setup.")
    print(f"Configuration: {path}", flush=True)
    config = validate(home, binary)
    print("Keywords: " + " / ".join(config["keywords"]))
    for name in config["providers"]:
        detail = (
            "installed (login checked when a request runs)"
            if shutil.which(name)
            else "not found. Install the CLI and run agent-bridge setup"
        )
        print(f"{name}: {detail}")


def status(home):
    pid = running(home)
    result = health(pid) if pid else None
    if not pid:
        bridge = "stopped. Run agent-bridge start"
        extension = "unavailable while the bridge is stopped"
    elif not result:
        bridge = "running but unresponsive; check the log"
        extension = "unavailable. Run agent-bridge stop, then agent-bridge start"
    else:
        bridge = "running"
        extension = "paired" if result["paired"] else "not paired; open the extension popup"
    print("Agent Bridge: " + bridge)
    print("Extension: " + extension)
    print(f"Logs: {home / 'logs/bridge.log'}")
    print(f"Extension folder: {home / 'extension'}", flush=True)
    report_config(home)
    integrations = result.get("integrations", {}) if result else {}
    slack = integrations.get("slack", {})
    if slack.get("error"):
        print("Last Slack request: " + slack["error"]["message"])
    github = integrations.get("github")
    if github:
        print(f"GitHub: {github['pending']} queued or running, {github['replies']} replies")
        if github.get("error"):
            print("Last GitHub request: " + github["error"])
    return bool(result and result["paired"])
