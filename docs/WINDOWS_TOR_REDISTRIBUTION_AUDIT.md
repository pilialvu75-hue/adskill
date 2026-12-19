# ADS Kill Windows: Tor Expert Bundle redistribution gate

This is inventory and qualification only, not a redistribution approval or legal opinion. No binaries are copied into the repository or published.

## Evidence for one exact archive

- [Official stable download and detached signature](https://dist.torproject.org/torbrowser/16.0.4/): `tor-expert-bundle-windows-x86_64-16.0.4.tar.gz` and corresponding `.asc`.
- Use the [Tor Project public signing key and verification instructions](https://support.torproject.org/tor-browser/getting-started/verifying-tor-browser/), pinning primary fingerprint `EF6E286DDA85EA2A4BA7DE684E2C6E8793298290`. Verify the downloaded bytes before extracting; the digest is a reproducibility record, not a replacement for the signature.
- [Windows audit run 50227726404](https://github.com/pilialvu75-hue/adskill/actions/runs/50227726404/job/154910149068) authenticated archive SHA-256 `a604c095282582fb7a466a47c945715f0ea148cbe8bbfe71a070970c702dbbd9`, then x64 PE `tor/tor.exe` SHA-256 `67a4e82af0ff88e04d0cda06d185ce9f140001f182d485295f6e0442925abf43`. Extracted only tor.exe; version and offline configuration checks passed on Windows. The log identifies every signed archive member (including docs). The initial audit filename heuristic missed `docs/*.txt`; do not rely on it.
- `tor.exe --version` from the exact program confirms Tor 0.4.9.18 (git-5c3821948ec0b73c), Libevent 2.1.13-stable, OpenSSL 3.5.10, Zlib 1.4. Liblzma and Libzstd are both N/A. No external runtime DLL from this archive was needed for these two commands; this does not assert that every OS/API dependency is fully enumerated.

## Minimal future scope and notices to preserve

If cleared to redistribute a minimal reader (Tor executable only), copy the exact signed archive's full notices unmodified into the package and make them accessible in the application/distribution:

| Runtime | Exact signed notice | SHA-256 | Upstream reference |
|---|---|---|---|
| Tor | `docs/tor.txt` | `5dc29ea302cc75db6db4a7c88d7b5d4638b4e0f5f1d2e6d21ce71f707470b766` | [Tor source LICENSE](https://gitlab.torproject.org/tpo/core/tor/-/blob/tor-0.4.9.18/LICENSE) |
| Libevent | `docs/libevent.txt` | `ff02effc9b331edcdac387d198691bfa3e575e7d244ad10cb826aa51ef085670` | [Libevent 2.1.13 LICENSE](https://github.com/libevent/libevent/blob/release-2.1.13-stable/LICENSE) |
| OpenSSL | `docs/openssl.txt` | `7d5450cb2d142651b8afa315b5f238efc805dad827d91ba367d8516bc9d49e7a` | [OpenSSL 3.5.10 source release](https://github.com/openssl/openssl/releases/tag/openssl-3.5.10) |
| zlib | `docs/zlib.txt` | `e32ff4e00d9d94930537635291da39e7e612703334bf6fde8c7f1686fe8a45a2` | [zlib 1.4 LICENSE](https://github.com/madler/zlib/blob/v1.4/LICENSE) |

The bundle also includes `data/geoip` and `data/geoip6` with headers crediting conversion from the IPFire Location database. Exclude both from a minimal package unless a tested feature precisely requires them. If later included, preserve the original headers, attribution and provenance of the conversion, include the [IPFire CC BY-SA 4.0 COPYING file](https://location.ipfire.org/databases/COPYING), and clear the share-alike requirements before redistribution. Do not copy Conjure, Lyrebird, their configs, notices, or tor-gencert into the minimal package. zstd is not an observed component of this Windows Tor runtime; Android and the full Expert Bundle's transports are different inventories.

## Unresolved gates (keep Windows Tor off the release)

1. Identify and capture the exact Tor Project build recipe from the 16.0.4 release tag, source and verified upstream signatures/digests for the runtime dependency closure. The signed artifact and its internal notices are verified; the complete source/rebuild provenance and any extra toolchain/crypto notice are not closed by this audit. Preserve all copyright, attribution, disclaimer and applicable NOTICE material in the resulting ZIP.
2. Published Windows Tor binary is `NotSigned` under Get-AuthenticodeSignature even though its archive signature is valid OpenPGP. Neither a digest nor the ZIP wrapper makes it Authenticode-trusted. No zero-cost trust path is confirmed for this distribution. Require explicitly approved trusted Windows packaging/signing and a launch test with Windows protections unchanged; no workaround.
3. Ship only after the actual non-elevated isolated-process text reader, fail-closed routing, no browser/credential sharing, and a real fixture-only network/quit test are independently verified. Base ADS Kill Windows can proceed without this component or a Tor-equivalence claim.

## Non-redistributable worker verification

The pinned digest is checked after verifying Tor Project's detached signature. The hosted lab starts only the exact extracted Tor executable, with empty defaults, a dedicated scratch directory and an explicit `DisableNetwork 1` configuration plus no SOCKS, control, HTTP tunnel, DNS, transparent, NATD, relay or directory listeners. A disposable non-admin account owns the process. The harness requires Tor's confirmation that networking is disabled, samples the host TCP/UDP table for that PID (only reciprocal established loopback endpoints within the same PID are allowed as local IPC; no listeners, UDP, or external peers), then explicitly force-stops the child and checks process and filesystem cleanup. Sampling is not a continuous packet capture or a proof of Tor connectivity. There is no product invocation, user PC access, network circuit, signed packaging or binary redistribution.

The [Tor Project release](https://blog.torproject.org/new-release-tor-browser-1604/) corroborates Tor 0.4.9.18 and OpenSSL 3.5.10. The full signed notices named above are still required if redistribution is later cleared, and the notice/dependency closure remains an open gate. [Microsoft's Windows app signing and reputation guidance](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation) distinguishes reputation and publisher signing. Successful execution on the Windows Server runner is **not** a Windows 11 Smart App Control acceptance result and is never a substitute for an approved trusted signing/distribution approach.
