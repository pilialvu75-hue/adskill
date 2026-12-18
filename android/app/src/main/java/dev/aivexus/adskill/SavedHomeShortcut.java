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
}
