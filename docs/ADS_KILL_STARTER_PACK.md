# Starter Pack in ADS Kill Android 0.1.12 beta 1

Integrates the AIVEXUS Starter Pack profile as far as the existing native Java
app supports it without changing package ID, VPN or browser. The official
scaffold and its updater/diagnostics runtime packages target Flutter and are
not embedded as Dart modules. No second update client or Flutter engine is
introduced. The existing native updater keeps its configuration and validation
of downloaded APKs. CI now runs the unchanged upstream APK gate before a
candidate can be treated as signed, using the existing app-specific key and a
public owner-confirmed certificate fingerprint.

- Tap **Ads Kill** seven times within five seconds for local diagnostics,
  including installed version, VPN status, measured memory and free space.
- Fixed-vocabulary update events remain in private local storage, with minute
  timestamps and a maximum of 48 records. No domains, URLs, crash text, or
  browsing history are passed to this module. No diagnostic upload.
- Historical exit categories are Android evidence for this package only
  (Android 11+); they are not a guarantee of crash capture.
- Beta Access, automatic diagnostics delivery and the Flutter UI are not
  included. The update cadence and native consent screens stay as before.

Candidate check: build and run the test suites, then on the S24 open the panel
in airplane mode, verify the installed version and local readings, return to the
home view, check updates when connected, and confirm the typed update event
survives reopening. Check that the popup guard and VPN stop still work.
The debug APK is not an in-place update for a differently signed APK.
