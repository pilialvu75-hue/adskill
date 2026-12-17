# ADS Kill Android HTTPS login fixture

This lab is loopback-only, uses exclusively synthetic credentials, and never
requires access to AIVEXUS, accounts, Google Play Services sign-in or a Galaxy.
It neither ships a key nor alters the Android system trust store or the release
configuration. Never install a fixture APK on a real device.

- `https://127.0.0.1:18443/login`: direct same-origin login; username/password
  inputs have standard autocomplete tokens and submit through a regular POST.
- `https://127.0.0.1:18443/start`: real TLS 302 to a second origin on port
  `19443`; POST on that origin leads back via a short-lived, single-use fixture
  code. The site's session cookie is Secure, HttpOnly and SameSite=Lax.
- `/reject-http`: deliberately offers an insecure destination for negative UI
  tests. There is no HTTP listener.
- Tests use `fixture-user` / `fixture-only-42`; these cannot access a real site.

`make_tls.sh` writes an isolated temporary CA and leaf certificate with the exact
loopback IP in its SAN. Start `server.py` with that leaf and key. `smoke.py` checks
the actual TLS connections, exact sign-in redirect, callback replay rejection,
sign-out and form behavior. None of the example credentials or callback values
are logged by the server.

For the emulator use `adb reverse` on both ports after boot. Copy the Android
Gradle project into a fresh temporary directory and mark it with
`.ads-kill-ephemeral-fixture-copy`. `overlay_debug.py` adds a certificate pin to
that copy's **debug** source set only; it refuses to replace an existing debug
manifest or operate on a real checkout. Do not retain, publish or transfer the
debug APK. `emulator_navigation.py` drives the real browser UI in guest
`emulator-5554`. Its verdict is separate from tests of any Autofill provider and
from all Galaxy, production cloud authentication or port-independent DNS claims.
