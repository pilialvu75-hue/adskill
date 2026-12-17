#!/usr/bin/env bash
set -euo pipefail
revision=874d92634723fb6c3af394087c3515002e6ff691
ndk="$ANDROID_HOME/ndk/28.2.13676358"
bin="$ndk/toolchains/llvm/prebuilt/linux-x86_64/bin"
abi="${1:-x86_64}"
case "$abi" in
  x86_64) rust_target=x86_64-linux-android; clang_target=x86_64-linux-android29 ;;
  arm64-v8a) rust_target=aarch64-linux-android; clang_target=aarch64-linux-android29 ;;
  *) exit 2 ;;
esac
out="$(pwd)/src/main/jniLibs/$abi"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
git -C "$work" init -q
git -C "$work" fetch -q --depth=1 https://github.com/pilialvu75-hue/adskill.git "$revision"
test "$(git -C "$work" rev-parse FETCH_HEAD)" = "$revision"
git -C "$work" archive FETCH_HEAD labs/brave-adblock-rust | tar -xf - -C "$work"
source="$work/labs/brave-adblock-rust"
cp native/gecko_bridge.rs "$source/src/gecko_bridge.rs"
printf '\nmod gecko_bridge;\n' >> "$source/src/lib.rs"
cargo_target_var="$(printf '%s' "$rust_target" | tr '[:lower:]-' '[:upper:]_')"
target_var="$(printf '%s' "$rust_target" | tr '-' '_')"
export "CARGO_TARGET_${cargo_target_var}_LINKER=$bin/$clang_target-clang"
export "CC_${target_var}=$bin/$clang_target-clang"
export "AR_${target_var}=$bin/llvm-ar"
(
  cd "$source"
  if [[ "${ADSKILL_TEST_EVERYDAY_RULES:-}" == 1 ]]; then
    cargo test --locked --lib every_day_tests -- --nocapture
  fi
  rustup target add "$rust_target"
  cargo fetch --locked --target "$rust_target"
  cargo rustc --release --locked --offline --target "$rust_target" --lib --crate-type staticlib
)
mkdir -p "$out"
"$bin/$clang_target-clang" -shared -fPIC -O2 -Wl,--no-undefined -Wl,--gc-sections -Wl,-z,max-page-size=16384 \
  native/jni.c "$source/target/$rust_target/release/libadskill_brave_host_probe.a" \
  -ldl -llog -lm -o "$out/libbrave_probe.so"
"$bin/llvm-strip" --strip-unneeded "$out/libbrave_probe.so"
"$bin/llvm-nm" -D "$out/libbrave_probe.so" | grep Java_dev_aivexus_geckoprobe_Probe_runMatcher
du -b "$out/libbrave_probe.so"
