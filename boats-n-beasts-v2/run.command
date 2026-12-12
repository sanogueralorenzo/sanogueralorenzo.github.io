#!/bin/zsh
set -e
cd -- "${0:A:h}"
export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
export PATH="$DOTNET_ROOT:$PATH"
engine="${GODOT_BIN:-}"
if [[ -z "$engine" ]]; then
  for candidate in /Applications/Godot_mono.app/Contents/MacOS/Godot \
    "$HOME/Applications/Godot_mono.app/Contents/MacOS/Godot" \
    "${commands[godot-mono]}" "${commands[godot]}" \
    "$PWD/.godot/toolchain/Godot_mono.app/Contents/MacOS/Godot" \
    "$PWD/../boats-n-beasts/.godot/toolchain/Godot_mono.app/Contents/MacOS/Godot"; do
    if [[ -x "$candidate" && "$("$candidate" --version)" == *mono* ]]; then
      engine="$candidate"
      break
    fi
  done
fi
if [[ -z "$engine" ]]; then
  print -u2 'Install Godot 4.7.2 .NET or set GODOT_BIN to its executable.'
  exit 1
fi
preview_mode=false
import_resources=false
preview_once=false
while (( $# )); do
  case "$1" in
    --preview) preview_mode=true; shift ;;
    --import) import_resources=true; shift ;;
    --once) preview_once=true; shift ;;
    *) break ;;
  esac
done
dotnet build --nologo --verbosity quiet
# A fresh checkout needs resource discovery; ordinary code/shader edits do not.
if $import_resources || [[ ! -f .godot/uid_cache.bin ]]; then
  "$engine" --headless --path "$PWD" --editor --import --quit
fi
if $preview_mode; then
  if ! $preview_once; then exec python3 tools/preview.py "$engine" "$@"; fi
  set -- art-sample.tscn "$@"
fi
exec "$engine" --path "$PWD" "$@"
