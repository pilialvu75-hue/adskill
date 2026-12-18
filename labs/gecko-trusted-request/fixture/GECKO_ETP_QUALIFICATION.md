# Native Gecko tracking protection: closed TLS qualification

The internal draft compiles against the GeckoView dependency pinned by ADS Kill
(162), not against newer online documentation. It builds a temporary APK only;
no product option, default, release, updater, cookie/permission/telemetry changes,
or Brave replacement enters the branch.

Verified exact source `51910894dae4c69a5cb176baf96ff52f645dace5`,
[emulator run 50220837457](https://github.com/pilialvu75-hue/adskill/actions/runs/50220837457).
Mozilla APIs used: [runtime content blocking](https://mozilla.github.io/geckoview/javadoc/mozilla-central/org/mozilla/geckoview/ContentBlocking.Settings.Builder.html),
[per-session setting](https://mozilla.github.io/geckoview/javadoc/mozilla-central/org/mozilla/geckoview/GeckoSessionSettings.html),
[engine block event](https://mozilla.github.io/geckoview/javadoc/mozilla-central/org/mozilla/geckoview/ContentBlocking.BlockEvent.html).

- With the stock session opt-in off, the test hostname's image reached the
  loopback HTTPS server. With it on, the test hostname got zero socket hits
  and Gecko produced one exact matching anti-tracking event with `isBlocking()`.
  The neutral third-party image reached the server once in both phases.
- Selector starts off and was toggled on/off/on; cookie behavior, private cookie
  behavior, cookie purging, ETP level and anti-tracking category masks matched
  default runtime settings before adopting the explicit Standard category.
  No preferences, test classification table or DNS path were added to the
  classifier. The test CA and HTTP CONNECT harness were disposable and confined to
  the emulator; the hostname was never contacted over the real Internet.
- Brave's optional pixel grant was not enabled. This does not qualify broad
  tracker coverage, authenticated pages, YouTube, a 40-request burst, lists
  updates, or physical Galaxy behavior. No synthetic tracker content leaves
  CI, and no URI was written from the block callback.

ETP is a separately named Mozilla engine policy. The session boolean is not
an exact-origin or exact-document authorization. If integrating an explicitly
opt-in mode, give transparent tab-wide semantics or prove engine-side handoff
and revocation before admitting new-site or auth requests. Keep normal
authentication on its existing path until tested. Existing Brave experiments
remain independent; this proof does not meet a request for Brave Shields.
