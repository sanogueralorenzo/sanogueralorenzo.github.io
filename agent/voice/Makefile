APP = .build/Agent\ Voice.app
RTC = .build/WebRTC.xcframework/macos-x86_64_arm64
ARCHIVE = .build/webrtc.zip
SHA256 = 34c3be7fbb40818e1f56215d58998811771692c8324d4583a1237ecc6fbaffa7
SIGN_IDENTITY ?= -

$(APP)/Contents/MacOS/Agent\ Voice: $(wildcard macos/Sources/*.swift) macos/Info.plist session.mjs ../src/local.ts macos/bridge.mjs Makefile $(RTC)/WebRTC.framework/WebRTC
	mkdir -p $(APP)/Contents/{MacOS,Frameworks,Resources}
	cp macos/Info.plist $(APP)/Contents/
	mkdir -p $(APP)/Contents/Resources/{voice,src}
	cp session.mjs macos/bridge.mjs $(APP)/Contents/Resources/voice/
	cp ../src/local.ts $(APP)/Contents/Resources/src/
	test -n "$$(command -v node)" && test -n "$$(command -v codex)"
	printf '%s' "$$(dirname "$$(command -v node)"):$$(dirname "$$(command -v codex)"):/usr/bin:/bin" > $(APP)/Contents/Resources/paths
	ditto $(RTC)/WebRTC.framework $(APP)/Contents/Frameworks/WebRTC.framework
	MACOSX_DEPLOYMENT_TARGET=14.0 xcrun swiftc -O -whole-module-optimization macos/Sources/*.swift -F $(RTC) -framework WebRTC -Xlinker -rpath -Xlinker @executable_path/../Frameworks -o "$@"
	codesign --force --sign "$(SIGN_IDENTITY)" $(APP)/Contents/Frameworks/WebRTC.framework
	codesign --force --sign "$(SIGN_IDENTITY)" $(APP)
	codesign --verify --deep --strict $(APP)

$(RTC)/WebRTC.framework/WebRTC:
	mkdir -p .build
	curl -fL --retry 2 https://github.com/stasel/WebRTC/releases/download/159.0.0/WebRTC-M159.xcframework.zip -o $(ARCHIVE)
	echo "$(SHA256)  $(ARCHIVE)" | shasum -a 256 -c -
	unzip -qo $(ARCHIVE) -d .build 'WebRTC.xcframework/macos-*/*'

run: $(APP)/Contents/MacOS/Agent\ Voice
	open $(APP)

.PHONY: run
.DELETE_ON_ERROR:
