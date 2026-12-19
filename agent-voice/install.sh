#!/bin/sh
set -eu

require() {
    for tool in "$@"; do
        command -v "$tool" >/dev/null || { echo "Missing $tool" >&2; exit 1; }
    done
}

install_voice() {
    require node codex
    node -e 'if (parseInt(process.versions.node) < 22) process.exit(1)' || { echo "Node.js 22+ required" >&2; exit 1; }
    bin="$HOME/.local/bin"
    mkdir -p "$bin"
    case "$(uname -s)" in
        Darwin)
            require make xcrun curl unzip
            make
            mkdir -p "$HOME/Applications"
            app="$HOME/Applications/Agent Voice.app"
            if [ -d "$app" ]; then
                test "$(plutil -extract CFBundleIdentifier raw "$app/Contents/Info.plist")" = io.github.sanogueralorenzo.agent-voice
                macos/agent-voice stop 2>/dev/null || true
            fi
            ditto ".build/Agent Voice.app" "$app"
            codesign --verify --deep --strict "$app"
            install -m 755 macos/agent-voice "$bin/agent-voice"
            echo "Open $app and grant Input Monitoring, then tap Fn."
            ;;
        Linux)
            require npm systemctl systemd-run pacat
            base="$HOME/.local/share/agent-voice"
            mkdir -p "$base/linux"
            cp linux/package*.json "$base/linux/"
            npm ci --prefix "$base/linux" --ignore-scripts --no-audit --no-fund
            (cd "$base/linux" && node -e "require('@roamhq/wrtc')")
            cp session.mjs "$base/"
            cp linux/call.mjs "$base/linux/"
            printf '%s' "$(dirname "$(command -v node)"):$(dirname "$(command -v codex)"):$(dirname "$(command -v pacat)")" > "$base/paths"
            install -m 755 linux/agent-voice "$bin/agent-voice"
            echo "Bind $bin/agent-voice to a desktop shortcut to toggle calls."
            ;;
        *) echo "Supported platforms are macOS and Linux." >&2; exit 1 ;;
    esac
    echo "Installed $bin/agent-voice"
}

if [ "$(basename "$0")" = install.sh ]; then
    cd "$(dirname "$0")"
else
    require git
    tmp=$(mktemp -d)
    trap 'rm -r "$tmp"' EXIT
    git clone --quiet --depth 1 --filter=blob:none --no-checkout --branch main \
        https://github.com/sanogueralorenzo/sanogueralorenzo.github.io.git "$tmp/repo"
    cd "$tmp/repo"
    git checkout --quiet HEAD -- agent-voice
    cd agent-voice
fi
install_voice
