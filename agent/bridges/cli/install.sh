#!/bin/sh
set -eu
cd "$(dirname "$0")"
cargo build --release --locked
bin="$HOME/.local/bin"
mkdir -p "$bin"
stage=$(mktemp "$bin/agent-run.XXXXXX")
trap 'rm -f "$stage"' EXIT
install -m 755 "${CARGO_TARGET_DIR:-target}/release/agent-run" "$stage"
mv -f "$stage" "$bin/agent-run"
echo "Installed $bin/agent-run"
