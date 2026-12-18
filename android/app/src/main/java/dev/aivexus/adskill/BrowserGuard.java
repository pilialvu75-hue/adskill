package dev.aivexus.adskill;

import java.net.URI;
import java.util.Locale;

/** Local URL policy. It neither fetches nor redirects a page. */
final class BrowserGuard {
    private BrowserGuard() {}

    static URI https(String raw) {
        try {
            URI uri = URI.create(raw);
            String host = uri.getHost();
            if (!"https".equalsIgnoreCase(uri.getScheme()) || host == null
                || uri.getRawUserInfo() != null || host.endsWith(".")
                || uri.getPort() == 0 || uri.getPort() > 65535) return null;
            return uri;
        } catch (IllegalArgumentException | NullPointerException ignored) {
            return null;
        }
    }

    static String origin(URI uri) {
        int port = uri.getPort() < 0 ? 443 : uri.getPort();
        return uri.getHost().toLowerCase(Locale.ROOT) + ":" + port;
    }

    static boolean allowNavigation(String approvedOrigin, URI target) {
        return target != null && origin(target).equals(approvedOrigin);
    }

    static boolean blockResource(String approvedOrigin, URI target, boolean mainFrame) {
        if (mainFrame) return !allowNavigation(approvedOrigin, target);
        return target != null && !allowNavigation(approvedOrigin, target)
            && BlockRules.shouldBlock(target.getHost());
    }
}
