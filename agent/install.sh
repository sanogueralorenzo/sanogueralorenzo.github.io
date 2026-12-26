#!/bin/sh
set -eu
cd "$(dirname "$0")"

npm install --prefix "$HOME/.local/lib/agent" --no-save --omit=optional --legacy-peer-deps --ignore-scripts @anthropic-ai/claude-agent-sdk@0.3.358
./audio/install.sh
npm --prefix web ci
npm --prefix web run build
cargo build --release --locked

umask 077
state="$HOME/.agent"
remote="$HOME/.agent-remote"
bin="$HOME/.local/bin"
mkdir -p "$state" "$bin"
if [ -d "$remote" ] && [ ! -e "$state/remote-imported" ]; then
    for item in config.json devices unsent-draft.txt workspace shared; do
        if [ -e "$remote/$item" ] && [ ! -e "$state/$item" ]; then
            cp -R "$remote/$item" "$state/"
        fi
    done
    touch "$state/remote-imported"
fi

stage=$(mktemp "$bin/agent.XXXXXX")
trap 'rm -f "$stage"' EXIT
install -m 755 target/release/agent "$stage"
mv -f "$stage" "$bin/agent"
echo "Installed $bin/agent. Run agent start and agent pair."
