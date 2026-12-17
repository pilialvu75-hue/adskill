package dev.aivexus.geckoprobe;

import java.net.URI;
import java.util.Locale;
import java.util.Set;

/**
 * Persistence seam, not a navigation filter or network/DNS assertion.
 * The embedder supplies explicit surface classification and session/generation from native UI events.
 * UI thread only. One instance per tab. A LAB commit must never become a real history row.
 */
final class CommittedPublicDocument {
    enum Surface { UNKNOWN, PUBLIC_BROWSER, PRIVATE_BROWSER, AUTH, TOR, LAB }
    record Current(String url, long generation) {}
    private static final Set<String> SENSITIVE = Set.of(
            "auth", "authenticate", "authentication", "authorize", "cas", "callback", "login", "log-in",
            "logout", "oauth", "oauth2", "oidc", "openid", "openid-connect", "password", "passkey",
            "recover", "reset", "saml", "signin", "sign-in", "signout", "sign-out", "sso", "token",
            "verification", "verify", "cdn-cgi", ".well-known");
    private final Object session;
    private long generation;
    private String loading, visible;
    private Current current;
    private Surface surface = Surface.UNKNOWN;

    CommittedPublicDocument(Object session) {
        this.session = java.util.Objects.requireNonNull(session);
    }

    long invalidate() {
        current = null;
        loading = null;
        visible = null;
        surface = Surface.UNKNOWN;
        return ++generation;
    }

    long start(Object source, String uri, Surface context) {
        if (source != session) return -1;
        long id = invalidate();
        loading = uri;
        surface = context == null ? Surface.UNKNOWN : context;
        return id;
    }

    void location(Object source, long id, String address) {
        if (source != session || id != generation) return;
        visible = address;
        if (current != null && !current.url().equals(visible)) current = null;
    }

    void stop(Object source, long id, boolean success) {
        if (source != session || id != generation) return;
        current = success && surface == Surface.PUBLIC_BROWSER
                && loading != null && loading.equals(visible) && ordinaryAddress(loading)
                ? new Current(loading, id) : null;
    }

    Current currentPublic(Object actualVisibleSession, long expectedGeneration) {
        return actualVisibleSession == session && expectedGeneration == generation ? current : null;
    }

    private static boolean ordinaryAddress(String value) {
        var parsed = new HttpsNavigation(false).parse(value);
        if (parsed == null) return false;
        URI url = URI.create(parsed.raw());
        String host = url.getHost().toLowerCase(Locale.ROOT);
        if (url.getPort() != -1 && url.getPort() != 443 || url.getRawQuery() != null
                || url.getRawFragment() != null || host.indexOf('.') < 0 || host.indexOf(':') >= 0
                || host.matches("[0-9.]+") || host.matches(".*\\.(local|localhost|internal|test|invalid|example|onion|home\\.arpa)")
                || host.equals("example.com") || host.equals("example.net") || host.equals("example.org"))
            return false;
        String first = host.split("\\.")[0];
        if (SENSITIVE.contains(first) || first.equals("accounts") || first.startsWith("login-")) return false;
        String path = url.getRawPath();
        if (path == null || path.contains("%")) return false;
        for (String part : path.toLowerCase(Locale.ROOT).split("[/;.:@_+=]+")) {
            if (SENSITIVE.contains(part)) return false;
        }
        return true;
    }
}
