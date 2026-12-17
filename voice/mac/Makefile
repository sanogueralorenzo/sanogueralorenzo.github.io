APP = .build/Voice.app
SOURCES = $(wildcard Sources/*.swift)
SIGN_IDENTITY ?= -

$(APP)/Contents/MacOS/Voice: $(SOURCES) Info.plist Makefile
	mkdir -p $(APP)/Contents/MacOS
	cp Info.plist $(APP)/Contents/
	MACOSX_DEPLOYMENT_TARGET=14.0 xcrun swiftc -O -whole-module-optimization $(SOURCES) -o $@
	codesign --force --sign "$(SIGN_IDENTITY)" $(APP)
	codesign --verify --strict $(APP)

run: $(APP)/Contents/MacOS/Voice
	open $(APP)

.PHONY: run
.DELETE_ON_ERROR:
