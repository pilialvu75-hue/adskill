# Brave adblock-rust: isolated Linux-host feasibility probe

This experiment uses the [upstream engine](https://github.com/brave/adblock-rust/tree/v0.13.7), crate `adblock = 0.13.7` with the dependency graph locked, not Brave's browser, filters or configurations. Its two in-repository test rules are original and use reserved DNS names. The probe does not make HTTP or DNS requests, load real lists, run scripts, implement redirects, or connect to YouTube. Cargo only retrieves compiler/dependencies before the offline run. No dependency, JNI, packaging or signing change to ADS Kill Android.

From this directory (Rust 1.96.0):
```sh
cargo fetch --locked
cargo test --locked --offline
cargo build --release --locked --offline
./target/release/adskill-brave-host-probe
wc -c target/release/adskill-brave-host-probe
```

Seven synthetic HTTPS cases cover a third-party script match, explicit same-path exception, same registrable domain, resource-type exclusions (image and document), a hostname lookalike and an unrelated recommendation/script host. Two compile-fail doctests check the engine's thread traits. The timing is a warm host-matching loop, excludes URL parsing/building and Android/JNI, and is non-binding. The stripped size is the **Linux host executable**, not an Android .so, ZIP/APK delta, peak RAM measurement, or low-end phone claim.

The pinned feature set deliberately selects `embedded-domain-resolver` and `single-thread`, not cosmetic CSS validation or resource assembly. [Upstream](https://github.com/brave/adblock-rust/blob/v0.13.7/README.md#thread-safety-single-thread) states the optimized `single-thread` feature is not `Send + Sync`; disabling it can make the engine shareable, but Brave recommends single-thread access for performance. Test a separate design before allowing parallel WebView callback access: engine owned and built on a bounded worker, or a separately tested feature set, with upper latency bound/fallback, per-tab origin, accurate resource types, main-frame/auth exclusions, atomic updates, exact ABI size and physical Android/FPS measurements. Do not add `unsafe impl Send/Sync`. These tests do not establish HTTPS/auth compatibility, WebView request coverage, Brave Shields equivalence or production filter safety.

## First hosted observation

The [reproducible bootstrap run](https://github.com/pilialvu75-hue/adskill/actions/runs/49957005756) on GitHub Actions Ubuntu 24.04, Linux x86_64 / Intel Xeon Platinum 8573C, passed all seven matching cases and both compile-fail tests. With Rust 1.96.0 it reported **280,000 warm checks in 63.747 ms** and a **3,558,864-byte stripped host executable**. This is a one-run synthetic host observation and neither a prediction of phone speed nor an APK cost.

## Third-party notice

[`adblock` 0.13.7](https://crates.io/crates/adblock/0.13.7) is © the Brave/adblock-rust contributors and licensed MPL-2.0. The dependency is unmodified; source for this version is available [upstream](https://github.com/brave/adblock-rust/tree/v0.13.7) and via its [crate archive](https://static.crates.io/crates/adblock/adblock-0.13.7.crate). The upstream license is reproduced in `LICENSE-adblock-rust.txt`. This spike does not publish binaries. Before distributing an executable or Android linkage, review the exact locked dependency notices and provide the MPL-covered source and notices as applicable. No Brave branding or compatibility claims.
