# ADS Kill .24 → .25 controlled acceptance (draft, not release)

Do not run on a person's phone. No uninstall, clear-data, key provisioning, feeds or publication. Only use the public .24 APK from https://github.com/pilialvu75-hue/adskill/releases/tag/adskill-android-beta-v0.1.24-beta1 and the eventual authorized final .25 file; pin exact hashes, expected signer hash, versionCode/name and exact byte count from independently verified release/signing receipts before running. Don't infer the certificate or hash from the candidate. Do not send whole APKs or test keys to CI.

```sh
python3 acceptance.py --baseline official24.apk --baseline-sha <trusted-sha> \
 --candidate final25.apk --candidate-sha <trusted-sha> --cert <expected-sha256-cert> \
 --build-tools "$ANDROID_HOME/build-tools/36.0.0" --abi arm64-v8a \
 --size <exact-signed-bytes> --code <expected-code-greater-than-26>
```

Preflight validates the complete single-ABI native set, APK identity, hashes, current 120 MiB technical cap, and 16 KiB checks. The cap does NOT make an ARM64-only APK a safe legacy generic Aggiorna asset. If Android 15 ARM64 disposable device is unavailable, report install-over not verified; x86_64 runs are not evidence for ARM64. Prepare a snapshot of a compatible disposable emulator, freshly install exact .24, seed the app via visible UI. Re-run adding `--serial emulator-NNNN`; the script checks the installed baseline hash, asks for explicit confirmation, installs with `adb install -r` (never `-d`, `-t`, uninstall or clear), and checks the installed candidate hash.

Operator matrix: create a synthetic favorite with distinctive label; open a synthetic/public HTTPS path and verify it appears in history; set one non-default preference for ManhuaPlus and one per-site tracker exception; enable Android autofill preference without actual credentials if .24 supports it. Capture visible state with labels before and after, compare without reseeding, close/restart app and compare once more. Browser tabs that were not persisted by .24 cannot be preserved from memory after its process shuts down; test only data known to persist on the baseline. Do not seed real passwords, account cookies or history. Include exact device/ABI/API, test logs and redacted screenshots. If any item fails, report which persisted store regressed and leave installation state untouched for debugging. Separate launch/feature suite is required for .25; this checklist is not a complete runtime claim.

Controlled negative coverage: use the existing disposable-key Android 15 proof in [QA #72](https://github.com/pilialvu75-hue/adskill/actions/runs/50154326925/job/154660062669): same signer/package newer preserves synthetic files; Android rejects wrong signer, downgrade, unsigned; actual updater rejects equal versionCode, wrong versionName and missing ABI engine. Those were not stable signing or exact .25. This draft's unit test only checks native inventory mismatches. Do not put official APKs or keys into the debug-only fixture.
