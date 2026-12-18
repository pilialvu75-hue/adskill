#!/usr/bin/env bash
set -euo pipefail
repo_root="$(git rev-parse --show-toplevel)"
revision=874d92634723fb6c3af394087c3515002e6ff691
d="$(mktemp -d)"
git -C "$d" init -q
git -C "$d" fetch -q --depth=1 https://github.com/pilialvu75-hue/adskill.git "$revision"
test "$(git -C "$d" rev-parse FETCH_HEAD)" = "$revision"
git -C "$d" archive FETCH_HEAD labs/brave-adblock-rust | tar -xf - -C "$d"
crate="$d/labs/brave-adblock-rust"
cp "$repo_root/labs/brave-wasm-everyday/frontend.rs" "$crate/src/lib.rs"
sed -n '/^const EVERYDAY_RULES:/,/^);/p' "$repo_root/android/app/src/everydayCandidate/native/everyday.rs" > "$crate/src/everyday_rules.rs"
test "$(grep -Fc 'third-party' "$crate/src/everyday_rules.rs")" = 5
(cd "$crate" && rustup target add wasm32-unknown-unknown && cargo fetch --locked --target wasm32-unknown-unknown && cargo rustc --offline --locked --release --target wasm32-unknown-unknown --lib --crate-type cdylib)
wasm="$crate/target/wasm32-unknown-unknown/release/adskill_brave_host_probe.wasm"
test -s "$wasm"
wc -c "$wasm"

cp "$wasm" "$repo_root/android/app/src/everydayCandidate/assets/public-tracker/diagnostic-brave.wasm"
rm -rf "$d"
