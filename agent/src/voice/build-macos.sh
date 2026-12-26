#!/bin/sh
set -eu
dest="$1"
build=target/voice
rtc="$build/WebRTC.xcframework/macos-x86_64_arm64"
if [ ! -f "$rtc/WebRTC.framework/WebRTC" ]; then
    mkdir -p "$build"
    curl -fL --retry 2 https://github.com/stasel/WebRTC/releases/download/159.0.0/WebRTC-M159.xcframework.zip -o "$build/webrtc.zip"
    echo "34c3be7fbb40818e1f56215d58998811771692c8324d4583a1237ecc6fbaffa7  $build/webrtc.zip" | shasum -a 256 -c -
    unzip -qo "$build/webrtc.zip" -d "$build" 'WebRTC.xcframework/macos-*/*'
    rm "$build/webrtc.zip"
fi
if [ ! -x "$build/call" ] || [ src/voice/macos.swift -nt "$build/call" ] || [ src/voice/Info.plist -nt "$build/call" ] || [ "$0" -nt "$build/call" ]; then
    MACOSX_DEPLOYMENT_TARGET=14.0 xcrun swiftc -O src/voice/macos.swift -F "$rtc" -framework WebRTC \
        -Xlinker -rpath -Xlinker @executable_path \
        -Xlinker -sectcreate -Xlinker __TEXT -Xlinker __info_plist -Xlinker src/voice/Info.plist -o "$build/call"
fi
mkdir -p "$dest"
ditto "$rtc/WebRTC.framework" "$dest/WebRTC.framework"
codesign --force --sign - "$dest/WebRTC.framework"
install -m 755 "$build/call" "$dest/call"
