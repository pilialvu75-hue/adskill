# Tor per app — gates before shipping

This opt-in preview debugs only consent, app selection, and local country preferences inside the ADS Kill project.
`gradle -p android :app:assembleDebug -PadskillTorPerAppPreview=true`
produces an isolated debug ID, not an OTA, with no Internet permission or VPN service. The
stored app-private preferences are never consumed by DNS, the browser reader, or a router.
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

## Simultaneous app profiles — offline policy only

The detached policy experiment adds explicit Direct, Tor Automatic, and Tor with a mandatory
ISO 3166-1 alpha-2 country. No package or country is preselected. The offline preview screen
can save independent Automatic or preferred-country values for eligible apps, or leave apps
unassigned; it offers no Direct action. The prior local list, if still valid, is shown with
Automatic and migrates only on manual Save. Leaving the preview does not authorize anything.
There is no actual country routing and the choice does not promise a verified exit.
Its test matrix pairs synthetic profiles with synthetic exit observations and refuses wrong,
unverified, or unavailable exits, shared/ambiguous UIDs and resolver-only attribution.
“Direct” is an explicit policy decision, never the failure case of a Tor rule.

Future architecture to qualify: one Android VpnService, allowlist excludes explicitly Direct and
unselected apps; one packet classifier dispatches exact current-profile app flows to isolated
per-profile SOCKS/egress and DNS state (no shared mappings/cookies or borrowed readiness).
A readied route is not a verified exit. If pinned-region egress cannot be freshly verified for
a given route without leaking, it must never send a payload under the country promise.
This repo has no such implementation yet.

[ConnectivityManager.getConnectionOwnerUid](https://developer.android.com/reference/android/net/ConnectivityManager#getConnectionOwnerUid(int,%20java.net.InetSocketAddress,%20java.net.InetSocketAddress))
requires the active VPN and can return INVALID_UID. Don't infer package ownership from a
resolver UID or ambiguous/shared UID. Use positive test probes with concurrent FR-simulated,
IT-simulated, and automatic egress, distinct DNS/connection observations, and unselected controls.
Introduce delayed/closed sockets, dual-stack/UDP, system-owned DNS, package reinstall/UID reuse,
concurrent establishment and a drop in just one egress. Assert no cross-profile DNS or egress,
no direct selected flow, and that the independently healthy profiles remain eligible.
This is additional to the single-profile lab matrix; it is not packet-capture evidence.

## When a configured Tor profile is unavailable (offline UX contract)

The assessment distinguishes no isolated route, an unconfirmed exit country, a verified exit
in a different country, and a route whose evidence matches the preference. A saved preference
is never proof of a route. On failure it offers **Riprova** or **Rivedi preferenza** as
manual UI commands; reviewing neither saves a change nor starts any route. Neither command
silently selects another country or switches to direct traffic. `BLOCK` means only
“do not authorize an unverified route at this offline model boundary.” It is not a network
cutoff, does not touch unselected or unrelated apps, and has no Android runtime side effects.
Unknown/ambiguous ownership gets no warning action. No warning UI or VPN was activated.

The earlier separate expert choice below is a model only, not a feature of this assessment
or of the actual offline preview screen:

No protected flow silently becomes direct, but no permanent denial is intended. Only a 
currently attributed, affected app can show a warning:
**“Tor non disponibile per questa app. Se continui senza VPN, questa app userà la connessione normale.”**
Actions: **Riprova** · **Continua senza VPN**. Dismissing never authorizes a direct route.
A retry invalidates the previous choice token and requires a fresh successful attempt or warning.
Continuing is a manual, in-memory exception tied to the app, its verified UID, existing
configuration, and current incident/session. No saved country or saved rule changes. Recovery,
app/UID/profile changes, close or end of session revoke the exception. An unresolved or
shared UID, or a DNS request attributed only to the Android resolver, cannot unlock anything;
never show an all-app dismissal or silently alter other profiles. The state names represent
decisions in a pure lab model, not route changes, an Android overlay, notifications or a
VPN prompt. No app is opened by this model.

A future router must revalidate attribution and package identity at confirmation/transition,
not merely at initial warning. An active Android VPN's allowed-app list is not editable in
place. Safely implementing a temporary app exception while all other app routes stay intact
requires proof across app-scoped bypass activation and VPN transition; if this is impossible,
do not offer an exception whose scope the system cannot enforce. The lab still rejects every
**unapproved** direct flow; a later packet experiment would additionally need one authorized
synthetic app working directly, no direct flow for other selected apps, explicit consent/UID
race coverage, no automatic retry bypass, and expiry tests. Nothing in this change writes a
preference or interacts with a live VPN.
