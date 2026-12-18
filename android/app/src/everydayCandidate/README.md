# Everyday candidate, not Beta .25

This isolated `.dailyqa` debug package takes the existing application UI, Tor reader
and only these real Gecko Java/extension/native files. The old `.bravelab` and its
test certificates, proxy, browser beacons, emulator markers, QA entry and synthetic
credential providers stay outside this package. No release variant, OTA identity or
stable key may be used with this flag. Real Gecko uses its standard trust and a
private fresh profile with no import from WebView. The new browser is an explicit
action inside the normal app, not the released/default browser.

Inventory and emulator gate: `android/verify_everyday_candidate.py` and
the Everyday candidate workflow. The native build vendors no new filter list and
compiles only the reviewed pixel rules against the same pinned adblock-rust 0.13.7.
The DOM-only YouTube card rules do not change in-video playback.

The source snapshot is intentionally physically separate from test harness code.
When updating the app surface, port only non-fixture code and keep asset hashes,
ABI, signed-debug structure and deny-list checks intact. Integrated lab #94 tests
more feature combinations than this first candidate smoke; passing this smoke does
not replace physical Galaxy/Google Password Manager or release validation.
