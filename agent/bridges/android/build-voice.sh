#!/bin/sh
set -eu
cd "$(dirname "$0")"
native="$(cd ../../../voice/native && pwd)"
toolchain="$1/toolchains/llvm/prebuilt/$(uname -s | tr '[:upper:]' '[:lower:]')-x86_64/bin"
export CARGO_TARGET_DIR="$PWD/app/build/rust"
build() {
    abi="$1"
    target="$2"
    cc="$toolchain/${3}35-clang"
    dir="$PWD/app/build/generated/voice/$abi"
    mkdir -p "$dir"
    CC="$cc" AR="$toolchain/llvm-ar" RUSTC="$(rustup which rustc)" cargo build --locked --release --manifest-path "$native/Cargo.toml" --target "$target"
    "$cc" -shared -O2 -Wl,-z,max-page-size=16384 -Wl,--no-undefined -Wl,--exclude-libs,ALL -Wl,--gc-sections -Wl,-s \
        -I"$native" app/src/main/voice.c "$CARGO_TARGET_DIR/$target/release/libvoice_native.a" \
        -ldl -lm -llog -landroid -o "$dir/libvoice.so"
}
build arm64-v8a aarch64-linux-android aarch64-linux-android
build x86_64 x86_64-linux-android x86_64-linux-android
