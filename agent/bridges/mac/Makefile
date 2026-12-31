export MACOSX_DEPLOYMENT_TARGET = 14.0
APP = .build/Agent.app
SIGN_IDENTITY ?= -
SESSIONS = ../../engine/sessions
VOICE = ../../../voice/native

all:
	npm --prefix $(SESSIONS)/web ci
	npm --prefix $(SESSIONS)/web run build
	cargo build --manifest-path $(SESSIONS)/Cargo.toml --release --locked --features desktop --bin agent-host
	cargo build --manifest-path $(VOICE)/Cargo.toml --release --locked
	mkdir -p $(APP)/Contents/MacOS $(APP)/Contents/Helpers
	cp Info.plist $(APP)/Contents/
	cp $(SESSIONS)/target/release/agent-host $(APP)/Contents/Helpers/
	xcrun swiftc -target $(shell uname -m)-apple-macosx14.0 -O -whole-module-optimization Sources/*.swift -import-objc-header $(VOICE)/voice.h -L$(VOICE)/target/release -lvoice_native -framework Security -framework SystemConfiguration -o $(APP)/Contents/MacOS/Agent
	codesign --force --sign "$(SIGN_IDENTITY)" $(APP)/Contents/Helpers/agent-host
	codesign --force --sign "$(SIGN_IDENTITY)" $(APP)
	codesign --verify --strict --deep $(APP)

run: all
	open $(APP)

.PHONY: all run
