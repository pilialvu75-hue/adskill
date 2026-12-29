package dev.aivexus.adskill;

import java.util.Locale;
import java.util.Set;

/** Eligible user-saved page shortcuts. Never rewrites a link with private parameters. */
public final class SavedHomeShortcut {
    private static final Set<String> PRIVATE = Set.of("access", "account", "accounts", "auth",
            "authenticate", "authentication", "authorize", "callback", "cas", "cdn-cgi", "login",
            "log-in", "logout", "oauth", "oauth2", "oidc", "openid", "openid-connect", "passkey", "password",
            "recover", "reset", "saml", "session", "signin", "sign-in", "signout", "sign-out",
            "sso", "token", "verification", "verify", ".well-known");

    private SavedHomeShortcut() {}

    public static String page(String value) {
        if (value == null || value.length() > 2048) return null;
        var uri = BrowserGuard.https(value);
        if (uri == null || uri.getRawQuery() != null || uri.getRawFragment() != null
                || (uri.getPort() != -1 && uri.getPort() != 443)) return null;
        String host = uri.getHost().toLowerCase(Locale.ROOT);
        if (!host.contains(".") || host.matches("[0-9.]+") || host.indexOf(':') >= 0
                || host.matches(".*\\.(local|localhost|internal|test|invalid|example|onion|i2p|home\\.arpa)"))
            return null;
        for (String part : host.split("\\."))
            if (PRIVATE.contains(part) || part.startsWith("login-") || part.endsWith("-access")) return null;
        String path = uri.getRawPath();
        if (path == null || path.contains("%") || path.startsWith("//")) return null;
        for (String part : path.toLowerCase(Locale.ROOT).split("[/;.:@_+=]+"))
            if (PRIVATE.contains(part)) return null;
        return "https://" + host + (path.isEmpty() ? "/" : path);
    }
    /**
     * Explicit site shortcut for an ordinary address that has not qualified
     * for the page star. Never persists the page path, query or fragment. This is
     * NOT a browser-document proof and must never enable reading progress or grants.
     */
    public static String siteForExplicitSave(String value) {
        if (value == null || value.length() > 2048) return null;
        var uri = BrowserGuard.https(value);
        if (uri == null) return null;
        // Re-use the exact existing page policy on the path (without query/fragment).
        // Refuse ambiguous encoded paths and authentication surfaces, rather than
        // converting those pages into ordinary site offers.
        String cleanPage = page("https://" + uri.getRawAuthority()
                + (uri.getRawPath() == null ? "" : uri.getRawPath()));
        if (cleanPage == null) return null;
        String host = uri.getHost().toLowerCase(Locale.ROOT);
        if (Set.of("example.com", "example.net", "example.org", "home.arpa").contains(host)) return null;
        if (!ordinaryParameters(uri.getRawQuery())) return null;
        String fragment = uri.getRawFragment();
        if (fragment != null && (!fragment.matches("[A-Za-z0-9._/-]{0,256}")
                || sensitiveKey(fragment))) return null;
        return "https://" + host + "/";
    }

    /** The site-only star never certifies a page, reading progress or another origin. */
    public static String settledSite(String currentOrigin, String finishedUrl, String visibleUrl) {
        if (currentOrigin == null || !currentOrigin.equals(siteForExplicitSave(currentOrigin))) return null;
        return currentOrigin.equals(siteForExplicitSave(finishedUrl))
                && currentOrigin.equals(siteForExplicitSave(visibleUrl)) ? currentOrigin : null;
    }

    private static boolean ordinaryParameters(String query) {
        if (query == null || query.isEmpty()) return true;
        if (query.contains(";")) return false;
        for (String part : query.split("&", -1)) {
            String key = part.split("=", 2)[0];
            if (!key.matches("[A-Za-z0-9._-]{1,48}") || sensitiveKey(key)) return false;
        }
        return true;
    }

    private static boolean sensitiveKey(String key) {
        String normalized = key.toLowerCase(Locale.ROOT);
        for (String part : normalized.split("[._/-]+"))
            if (PRIVATE.contains(part)) return true;
        String compact = normalized.replaceAll("[._/-]", "");
        return compact.contains("token") || compact.contains("secret")
                || compact.contains("password") || compact.contains("credential")
                || compact.contains("session") || compact.contains("auth")
                || Set.of("code", "state", "key", "sig", "signature", "assertion", "samlrequest",
                        "samlresponse", "relaystate", "ticket", "nonce", "codeverifier", "codechallenge",
                        "redirecturi", "clientid", "responsetype", "granttype", "scope").contains(compact);
    }

}
