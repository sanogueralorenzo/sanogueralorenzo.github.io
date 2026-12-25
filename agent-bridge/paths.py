"""One private application directory for Agent Bridge."""
import os
from pathlib import Path


def app_home():
    return Path(os.environ.get('AGENT_BRIDGE_HOME') or Path.home() / '.local/share/agent-bridge').expanduser()
