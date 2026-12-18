# Everyday browser compatibility checkpoint (.26)

The 443 shown in a browser/source chooser is the default HTTPS port, not in
itself an error. This change normalizes the typed form and does not infer what
actual site failure the user encountered. No effect on the separate ETP
branch, .25, release settings, storage, cookies or access trust.

Baseline for Chrome/Brave/Firefox/Safari-style behavior:
- Address bar: distinguish a hostname or URL from a search; normalize default
  port, case and IDN, preserve a typed URL's valid path/query/fragment only for
  navigation. Aliases/user-info, local/onion and unsupported schemes are not
  silently broadened.
- HTTPS: canonical and cross-site HTTPS redirects should work in ordinary
  pages, never bypass certificates or fall back to HTTP on failure. Explicit
  HTTP remains unsupported and is explained, not silently upgraded.
- Errors: distinguish DNS, offline, network, certificate, TLS negotiation and
  malformed URL; show only static explanation and category code on a local
  error page. Unknown Gecko errors and the isolated Access flow retain their
  existing handling. No URL, query, credentials, referrer or certificate
  contents are used in the custom error or exposed for diagnostics.
- Next parity checks: deterministic NXDOMAIN/real Android offline fixture,
  certificate handshake variants, recovery/back/retry, authenticated AIVEXUS
  and login per existing trust limits, downloads and tabs across changes,
  physical Galaxy, foreground/background/restart. Popup/target=_blank remains
  denied pending a trusted gesture-only route and negative tests. No unsafe
  scheme overrides or silent external fallback.

References: [default HTTPS port](https://developer.mozilla.org/en-US/docs/Web/API/URL/host);
[Gecko error categories](https://mozilla.github.io/geckoview/javadoc/mozilla-central/org/mozilla/geckoview/WebRequestError.html).
