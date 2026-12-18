# Mozilla Standard protection per Everyday tab (.26 candidate)

This is stock GeckoView Enhanced Tracking Protection; it is not Brave
Shields, a website-specific custom filter, a private-browser mode, or an
in-video ads blocker. It is off by default. Under **Zoom e copia della pagina**,
the user can explicitly turn it on for the selected ordinary HTTPS tab; the
choice lasts for that tab and is not persisted. New tabs and cold starts
start with the existing stock default. Browser runtime prefs, cookie policies,
site permissions, Autofill settings and prior filters are not modified.

The available runtime must already report Mozilla's Standard category; the
feature does not switch presets. Activation needs the selected verified
ordinary document when opening and accepting the confirmation. The stock
setting is on the GeckoSession, not the URL. If AIVEXUS is entered from an
enabled tab the managed Access flow starts in a fresh session; the protected
tab rejects direct navigation to the exact Access hosts. Tor remains a
separate reader/process and does not receive the setting or browser session.

[Run 50237733366](https://github.com/pilialvu75-hue/adskill/actions/runs/50237733366)
on 18bcc4d used a temporary debug-signed .etpqa identity with the actual
product draft. The fixture CA and proxy stayed in the disposable emulator.
No tracker server or account was contacted externally. The TLS server saw:

- Default/disabled: classified tracker and neutral control delivered.
- Explicitly enabled: tracker request absent, neutral delivered.
- New tab on the same site: both delivered; switching back restored the
  enabled behavior in the original tab.
- An actual navigation into managed AIVEXUS opened a fresh session with
  protection off; no credentials, code or real Access page were used.
- Tor reader launched as a different process; return left the original
  protected tab in place. No Tor network activity was initiated by the test.

No ARM64 physical-device, real login, full tracker-list, or YouTube in-video
qualification is claimed. No publication or .25 changes. The independent
Brave WASM candidate remains inactive.
