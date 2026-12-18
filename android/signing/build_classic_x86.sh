#!/usr/bin/env bash
set -euo pipefail
out=android/app/build/singleFeedClassicJni/x86
mkdir -p "$out"
# No runtime entry point is called. Retains install compatibility for legacy x86 32-bit.
printf '%s\n' 'int adskill_classic_abi_marker(void) { return 1; }' > "$RUNNER_TEMP/adskill-classic-marker.c"
"$ANDROID_HOME/ndk/28.2.13676358/toolchains/llvm/prebuilt/linux-x86_64/bin/i686-linux-android29-clang" \
  -shared -fPIC -Wl,-z,max-page-size=16384 "$RUNNER_TEMP/adskill-classic-marker.c" -o "$out/libadskill_classic_marker.so"
