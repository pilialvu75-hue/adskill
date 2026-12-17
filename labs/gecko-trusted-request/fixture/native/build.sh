#!/usr/bin/env bash
set -euo pipefail
revision=874d92634723fb6c3af394087c3515002e6ff691
ndk="$ANDROID_HOME/ndk/28.2.13676358"
bin="$ndk/toolchains/llvm/prebuilt/linux-x86_64/bin"
out="$(pwd)/src/main/jniLibs/x86_64"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
git -C "$work" init -q
git -C "$work" fetch -q --depth=1 https://github.com/pilialvu75-hue/adskill.git "$revision"
test "$(git -C "$work" rev-parse FETCH_HEAD)" = "$revision"
git -C "$work" archive FETCH_HEAD labs/brave-adblock-rust | tar -xf - -C "$work"
source="$work/labs/brave-adblock-rust"
cp native/gecko_bridge.rs "$source/src/gecko_bridge.rs"
printf '\nmod gecko_bridge;\n' >> "$source/src/lib.rs"
export CARGO_TARGET_X86_64_LINUX_ANDROID_LINKER="$bin/x86_64-linux-android29-clang"
export CC_x86_64_linux_android="$CARGO_TARGET_X86_64_LINUX_ANDROID_LINKER"
export AR_x86_64_linux_android="$bin/llvm-ar"
(
  cd "$source"
  rustup target add x86_64-linux-android
  cargo fetch --locked --target x86_64-linux-android
  cargo rustc --release --locked --offline --target x86_64-linux-android --lib --crate-type staticlib
)
mkdir -p "$out"
"$bin/x86_64-linux-android29-clang" -shared -fPIC -O2 -Wl,--no-undefined -Wl,--gc-sections \
  native/jni.c "$source/target/x86_64-linux-android/release/libadskill_brave_host_probe.a" \
  -ldl -llog -lm -o "$out/libbrave_probe.so"
"$bin/llvm-strip" --strip-unneeded "$out/libbrave_probe.so"
"$bin/llvm-nm" -D "$out/libbrave_probe.so" | grep Java_dev_aivexus_geckoprobe_Probe_runMatcher
du -b "$out/libbrave_probe.so"
