package dev.aivexus.geckoprobe;

import java.net.URI;
import java.util.Locale;
import java.util.LinkedHashSet;

/** Per-session HTTPS admission. No trust, interception or cookie changes. UI thread only. */
final class HttpsNavigation {
    record Site(String origin, String raw) {}
    HttpsNavigation() {}

    Site parse(String raw) {
        if (raw == null || raw.length() > 8192 || !raw.startsWith("https://")
                || raw.indexOf('\\') >= 0 || raw.chars().anyMatch(c -> c <= 32 || c >= 127)) return null;
        try {
            URI url = URI.create(raw);
            if (url.getHost() == null || url.getRawUserInfo() != null) return null;
            String host = url.getHost().toLowerCase(Locale.ROOT);
            int port = url.getPort();
            if (port == 0 || port > 65535 || host.endsWith(".")) return null;
            return new Site("https://" + host + (port == -1 || port == 443 ? "" : ":" + port), raw);
        } catch (IllegalArgumentException e) { return null; }
    }

}
