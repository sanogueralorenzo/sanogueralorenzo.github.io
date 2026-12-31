#!/bin/sh
set -eu
cd "$(dirname "$0")"

lib="$HOME/.local/lib/agent"
set -- @anthropic-ai/claude-agent-sdk@0.3.358
case "$(uname)" in
    Darwin)
        sh src/voice/build-macos.sh "$lib/audio"
        ;;
    Linux)
        set -- "$@" @roamhq/wrtc@0.10.0 "@roamhq/wrtc-linux-$(node -p 'process.arch')@0.10.0"
        ;;
esac
npm install --prefix "$lib" --no-save --omit=optional --legacy-peer-deps --ignore-scripts "$@"
npm --prefix ../../engine/sessions/web ci
npm --prefix ../../engine/sessions/web run build
cargo build --release --locked

umask 077
bin="$HOME/.local/bin"
mkdir -p "$bin"
stage=$(mktemp "$bin/agent.XXXXXX")
trap 'rm -f "$stage"' EXIT
install -m 755 target/release/agent "$stage"
mv -f "$stage" "$bin/agent"
echo "Installed $bin/agent. Run agent start and agent pair."
