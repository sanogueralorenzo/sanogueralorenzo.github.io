#!/bin/sh
set -eu
cd "$(dirname "$0")"
dest="$HOME/.local/lib/agent/audio"
mkdir -p "$dest"
case "$(uname)" in
    Darwin)
        rtc=".build/WebRTC.xcframework/macos-x86_64_arm64"
        if [ ! -f "$rtc/WebRTC.framework/WebRTC" ]; then
            mkdir -p .build
            curl -fL --retry 2 https://github.com/stasel/WebRTC/releases/download/159.0.0/WebRTC-M159.xcframework.zip -o .build/webrtc.zip
            echo "34c3be7fbb40818e1f56215d58998811771692c8324d4583a1237ecc6fbaffa7  .build/webrtc.zip" | shasum -a 256 -c -
            unzip -qo .build/webrtc.zip -d .build 'WebRTC.xcframework/macos-*/*'
        fi
        MACOSX_DEPLOYMENT_TARGET=14.0 xcrun swiftc -O main.swift -F "$rtc" -framework WebRTC \
            -Xlinker -rpath -Xlinker @executable_path \
            -Xlinker -sectcreate -Xlinker __TEXT -Xlinker __info_plist -Xlinker Info.plist -o .build/call
        ditto "$rtc/WebRTC.framework" "$dest/WebRTC.framework"
        codesign --force --sign - "$dest/WebRTC.framework"
        install -m 755 .build/call "$dest/call"
        ;;
    Linux)
        cp call.mjs package.json package-lock.json "$dest/"
        (cd "$dest" && npm ci --ignore-scripts)
        ;;
esac
