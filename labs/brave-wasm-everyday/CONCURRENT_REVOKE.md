# .26 shadow revocation race, verified not atomic

[Run 50228159209](https://github.com/pilialvu75-hue/adskill/actions/runs/50228159209)
at `a76b02e` uses a temporary Android build and closed loopback TLS. It does
not add cancel logic, contact live trackers, update Gecko, change .25, or
publish anything.

1. Under consent, the original page's first request produces a true WASM
   shadow match. The test begins pause but delays retirement in the receiving
   extension. A second actual page-attributed request in that window still
   produces true; once the revoke is processed and observed, the third
   produces false. The proxy sees all three requests. This is a reproducible
   counterexample to atomically retiring upon the native UI event. Artificial
   delay exposes the window; the test does not estimate on-device frequency.
2. A browser-issued same-URL reload advances the commit and the navigation
   epoch. A subsequent lookup of the captured old frame/document fails and the
   fourth request from the new load is passed. This supports generation
   binding and does not establish BFCache behavior.
3. A preliminary variant intentionally/incorrectly loaded the image from the
   content-script principal and the existing request provenance checks rejected
   it. The verified harness invokes the handler in the controlled page
   so the request has the genuine top-document principal. No guard was weakened.

A version bump does not fix the missing lifecycle proof on current evidence:
[Mozilla Firefox-main schema](https://searchfox.org/firefox-main/source/toolkit/components/extensions/schemas/web_request.json)
and [its WebRequest adapter](https://searchfox.org/firefox-main/source/toolkit/components/extensions/parent/ext-webRequest.js)
do not expose `documentLifecycle`, and [MDN compatibility data](https://raw.githubusercontent.com/mdn/browser-compat-data/main/webextensions/api/webRequest.json)
marks Firefox unsupported with Android mirroring it. That is source evidence,
not a claim that newer Gecko can never expose a different signal.

Keep cancel disabled. A future shadow-only handshake must retire before a
tab/pause transition is committed to the user and prohibit fallback on a
missing ACK. A UI handshake alone cannot prove app background, BFCache,
or a browser-driven navigation against all competing requests. Without a
browser-owned active-document signal under those scenarios, fail open.
