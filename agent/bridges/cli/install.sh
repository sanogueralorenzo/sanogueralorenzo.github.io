#!/bin/sh
set -eu
cd "$(dirname "$0")"
case "${1:-}" in
    "") set -- ;;
    --remote) set -- --features remote ;;
    *) echo "Usage: ./install.sh [--remote]" >&2; exit 1 ;;
esac
cargo build --release --locked "$@"
bin="$HOME/.local/bin"
mkdir -p "$bin"
stage=$(mktemp "$bin/agent-run.XXXXXX")
trap 'rm -f "$stage"' EXIT
install -m 755 "${CARGO_TARGET_DIR:-target}/release/agent-run" "$stage"
mv -f "$stage" "$bin/agent-run"
echo "Installed $bin/agent-run"
