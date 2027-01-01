export MACOSX_DEPLOYMENT_TARGET = 14.0
APP = .build/Voice.app
SIGN_IDENTITY ?= -
CORE = ../core

all:
	cargo build --manifest-path $(CORE)/Cargo.toml --features native --release --locked
	mkdir -p $(APP)/Contents/MacOS
	cp Info.plist $(APP)/Contents/
	xcrun swiftc -target $(shell uname -m)-apple-macosx14.0 -O -whole-module-optimization Sources/*.swift -import-objc-header $(CORE)/voice.h -L$(CORE)/target/release -lvoice_core -framework Security -framework SystemConfiguration -o $(APP)/Contents/MacOS/Voice
	codesign --force --sign "$(SIGN_IDENTITY)" $(APP)
	codesign --verify --strict $(APP)

run: all
	open $(APP)

.PHONY: all run
