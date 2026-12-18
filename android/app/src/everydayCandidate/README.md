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

The debug-only package compresses native libraries and DEX using Android Gradle
Plugin packaging. `-PadskillEverydayCandidateRaw=true` builds a second
comparison APK with the same sources; it is not a second release channel.
The qualification gate compares content hashes and verifies native alignment
in both builds. ARM64 inventory/signature results are cross-build evidence;
ordinary HTTPS runtime smoke uses the compressed x86_64 APK on an emulator.

In DailyQA, **Apri browser** is the normal dashboard action; **Browser classico
(WebView)** is a separate explicit route with its own data. Android's existing
browser selection remains in control. The system entry passes only a validated
HTTPS URI, not grants, headers, referrer, actions or caller extras. Site popups
remain denied; this is not a switch of the released engine.

History supports off, tab-local RAM, and a separate explicit local opt-in. Local
history stores up to 30 verified public HTTPS homes in Android's no-backup
folder. It does not save full URLs, queries, fragments, access pages or legacy
WebView history. Unlike classic history, reopening shows the site's home, not a
previous article. Clear and disable/delete are available independently of RAM.
