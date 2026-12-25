#!/bin/sh
set -eu

require() {
    for tool in "$@"; do
        command -v "$tool" >/dev/null || { echo "Missing $tool" >&2; exit 1; }
    done
}

install_voice() {
    require node codex
    node -e 'if (parseInt(process.versions.node) < 26) process.exit(1)' || { echo "Node.js 26+ required" >&2; exit 1; }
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
            echo "Open $app and grant Input Monitoring, then tap Fn."
            ;;
        Linux)
            require npm systemctl systemd-run pacat
            base="$HOME/.agent/voice"
            mkdir -p "$base/linux" "$base/../src"
            cp ../src/local.ts "$base/../src/"
            cp linux/package*.json "$base/linux/"
            npm ci --prefix "$base/linux" --ignore-scripts --no-audit --no-fund
            (cd "$base/linux" && node -e "require('@roamhq/wrtc')")
            cp session.mjs "$base/"
            cp linux/call.mjs "$base/linux/"
            printf '%s' "$(dirname "$(command -v node)"):$(dirname "$(command -v codex)"):$(dirname "$(command -v pacat)")" > "$base/paths"
            echo "Bind agent voice to a desktop shortcut to toggle calls."
            ;;
        *) echo "Supported platforms are macOS and Linux." >&2; exit 1 ;;
    esac
    echo "Installed voice controls. Run agent voice."
}

cd "$(dirname "$0")"
install_voice
