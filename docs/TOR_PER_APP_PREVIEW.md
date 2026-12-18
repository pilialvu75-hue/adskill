# Tor per app — gates before shipping

This opt-in preview debugs only consent and app selection, inside the ADS Kill project.
`gradle -p android :app:assembleDebug -PadskillTorPerAppPreview=true`
produces an isolated debug ID, not an OTA, with no Internet permission or VPN service. The
stored app-private list is never consumed by DNS, the browser reader, or a router.
Only launcher-visible installed apps in the current profile are candidates; other profiles and
ADS Kill are excluded. This is not a security boundary for a future router. Future activation
must freshly resolve package, signer, user and complete UID ownership, reject unknown
visibility/shared UIDs and revalidate on package and profile changes, before any tunnel swap.

[Android VPN](https://developer.android.com/develop/connectivity/vpn) confirms a single active
VPN per user/profile and that an empty allowlist routes all apps. Never establish with an empty
or partially rejected allowlist. Existing DNS remains the normal default; no parallel Tor VPN.
Automatic Tor exit selection does not imply a guaranteed shared IP/circuit or per-app country control.
[Orbot's top-level LICENSE](https://github.com/guardianproject/orbot-android/blob/master/LICENSE)
is BSD-3-Clause style; if later adapting anything, pin the upstream revision and audit notices
and source obligations of every binary/dependency independently. This preview imports none.

## Next controlled lab (not run, no tunnel implemented)

`python3 tools/qa/tor_per_app_counter_gate.py` checks the verifier with synthetic counters only.
With a JSON file argument it checks future sanitized observer counts; it cannot authenticate provenance.

Use a disposable API 35 guest with selected and unselected synthetic app UIDs and only
host-local dual-stack endpoints (no real client traffic, public DNS, public relay, or credentials).
Record endpoint **counts** and UID labels, no content/sensitive data. Compare the same addresses
over a fake local Tor-compatible transport and an independent underlying observer; prove the
observer is capable of seeing a known control first. An in-process mock is not tunnel evidence.
Gate each observed failure independently:

| Scenario | Selected | Unselected / underlying observer |
| --- | --- | --- |
| Approved allowlist | Proxy TCP/IPv4 + TCP/IPv6; no direct SYN | Baseline unaffected outside swap |
| DNS A/AAAA and TCP/UDP fallback attempt | Approved tunnel resolution only or blocked | Zero DNS/DoT probe leakage |
| UDP, QUIC, malformed packet and unroutable IPv6 | Drop when unsupported, no direct traffic | Zero labeled probes |
| Slow startup, endpoint refusal, crash, network loss | No connection until usable; held until safe resumptions | No direct selected probes |
| DNS → Tor, Tor → DNS, service death and revocation | No silent switch to direct traffic; if Android removes TUN, characterize inability to guarantee this without OS lockdown | Record actual interruption; don't claim unchanged service if OS lockdown blocks others |

No default VPN change, no real-network test, no artifact release until separately approved.
The integrated text reader is independent; no Tor Browser anonymity equivalence.
