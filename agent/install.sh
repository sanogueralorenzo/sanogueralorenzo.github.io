#!/bin/sh
set -eu
cd "$(dirname "$0")"
node -e 'if (parseInt(process.versions.node) < 26) throw Error("Install Node 26 or later")'
bin="$HOME/.local/bin"
mkdir -p "$bin"
mkdir -p -m 700 "$HOME/.agent"
if [ -e "$bin/agent" ] && [ ! -L "$bin/agent" ]; then
    echo "An existing executable occupies $bin/agent" >&2
    exit 1
fi
npm ci --ignore-scripts --no-audit --no-fund
(cd client && ./gradlew :shared:wasmJsBrowserDistribution)
if [ -d "$HOME/Applications/Agent Remote.app" ] || [ -d "$HOME/Applications/Agent.app" ] && [ "$(uname)" = Darwin ]; then
    (cd client && ./gradlew :shared:createDistributable -Pcompose.desktop.packaging.checkJdkVendor=false)
    app="$HOME/Applications/Agent.app"
    if [ -d "$app" ]; then
        test "$(plutil -extract CFBundleIdentifier raw "$app/Contents/Info.plist")" = com.sanogueralorenzo.agentremote
        mv "$app" "$HOME/.agent/desktop-$(date +%s).app"
    fi
    ditto client/shared/build/compose/binaries/main/app/Agent.app "$app"
    if [ -d "$HOME/Applications/Agent Remote.app" ]; then
        test "$(plutil -extract CFBundleIdentifier raw "$HOME/Applications/Agent Remote.app/Contents/Info.plist")" = com.sanogueralorenzo.agentremote
        mv "$HOME/Applications/Agent Remote.app" "$HOME/.agent/desktop-remote-$(date +%s).app"
    fi
fi
if [ -f "$HOME/.local/share/agent-bridge/config.json" ] || [ -f "$HOME/.local/share/agent-bridge/integrations/slack/config.json" ]; then
    python3 integrations/cli.py setup
fi
if [ -d "$HOME/Applications/Agent Voice.app" ] || [ -d "$HOME/.local/share/agent-voice/linux" ]; then
    ./voice/install.sh
fi
if [ "$(uname)" = Darwin ] && launchctl list com.sanogueralorenzo.agentremote.host >/dev/null 2>&1; then
    launchctl remove com.sanogueralorenzo.agentremote.host
fi
if node src/service.ts status >/dev/null; then node src/service.ts stop; fi
node src/migrate.ts
ln -sfn "$PWD/src/service.ts" "$bin/agent"
echo "Run agent start, then agent pair."
