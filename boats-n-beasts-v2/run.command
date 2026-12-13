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
if [[ "${1:-}" == --export ]]; then
  output="$PWD/build/Boats n Beasts - The Cursed Seas"
  mkdir -p "$PWD/build"
  staging=$(mktemp -d "$PWD/build/export.XXXXXXXX")
  trap 'rm -rf -- "$staging"' EXIT
  package="$staging/${output:t}"
  app="$package/Boats n Beasts.app"
  mkdir -p "$package"
  "$engine" --audio-driver Dummy --path "$PWD" --export-release macOS "$app"
  codesign --verify --deep --strict --all-architectures "$app"
  packages=$(dotnet nuget locals global-packages --list --force-english-output)
  version=$(plutil -extract runtimeOptions.includedFrameworks.0.version raw -o - "$app/Contents/Resources/data_BoatsNBeasts_macos_arm64/BoatsNBeasts.runtimeconfig.json")
  runtime="${packages#*: }/microsoft.netcore.app.runtime.osx-arm64/$version"
  notices="$package/Licenses"
  mkdir -p "$notices"
  cp ../LICENSE "$notices/Boats n Beasts.txt"
  install -m 644 "$runtime/LICENSE.TXT" "$notices/Dotnet.txt"
  install -m 644 "$runtime/THIRD-PARTY-NOTICES.TXT" "$notices/Dotnet-Third-Party.txt"
  "$engine" --headless --path "$PWD" --script tools/notices.gd -- "$notices/Godot.txt"
  LC_ALL=en_US.UTF-8 /usr/bin/bsdtar --format zip --no-mac-metadata --no-xattrs --no-acls -cf "$package.zip" -C "$staging" "${package:t}"
  if [[ -d "$output" ]]; then mv "$output" "$staging/previous"; fi
  mv "$package" "$output"
  mv -f "$package.zip" "$output.zip"
  print -r -- "$output.zip"
  exit 0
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
  "$engine" --headless --path "$PWD" --import
fi
if $preview_mode; then
  if ! $preview_once; then exec python3 tools/preview.py "$engine" "$@"; fi
  set -- art-sample.tscn "$@"
fi
exec "$engine" --path "$PWD" "$@"
