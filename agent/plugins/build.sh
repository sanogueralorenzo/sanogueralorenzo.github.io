#!/bin/sh
set -eu
cd "$(dirname "$0")"
bin="$HOME/.local/lib/agent/plugins"
mkdir -p "$bin"
export CARGO_TARGET_DIR="$PWD/target"
if [ "$#" -eq 0 ]; then
    for entry in */src/main.rs; do
        [ -f "$entry" ] || continue
        set -- "$@" "${entry%%/*}"
    done
fi
for name do
    case "$name" in
        ""|*[!a-z0-9-]*) echo "Invalid plugin name" >&2; exit 1 ;;
    esac
    cargo build --release --locked --manifest-path "$name/Cargo.toml"
    stage=$(mktemp "$bin/.$name.XXXXXX")
    install -m 755 "$CARGO_TARGET_DIR/release/$name" "$stage"
    mv -f "$stage" "$bin/$name"
done
