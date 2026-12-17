package dev.aivexus.adskill;

import java.net.URI;

/** No WebView data or origin changes; only a user-confirmed address can leave the app. */
final class TorHandoff {
    static final String PACKAGE = "org.torproject.torbrowser";
    private TorHandoff() {}

    // Standalone input, deliberately never passed through BrowserAddress or a WebView.
    static String newAddress(String raw) {
        if (raw == null || raw.length() > 2048) return null;
        URI direct = BrowserGuard.https(raw.strip());
        return direct == null ? null : target(direct.toASCIIString(), BrowserGuard.origin(direct));
    }

    static String target(String raw, String approvedOrigin) {
        if (raw == null || raw.length() > 2048) return null;
        URI page = BrowserGuard.https(raw);
        if (!BrowserGuard.allowNavigation(approvedOrigin, page)) return null;
        // A search URL without its query is not the page being shared; don't transfer it.
        if ("duckduckgo.com".equalsIgnoreCase(page.getHost()) && page.getRawQuery() != null
                && (page.getRawPath().isEmpty() || "/".equals(page.getRawPath()))) return null;
        // Preserve the encoded path; URI's multi-arg constructors would re-encode it.
        return page.toASCIIString().split("[?#]", 2)[0];
    }
}
