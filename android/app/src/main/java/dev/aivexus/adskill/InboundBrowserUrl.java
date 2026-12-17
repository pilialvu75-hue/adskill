package dev.aivexus.adskill;

import java.net.URI;
import java.util.Locale;

final class InboundBrowserUrl {
    private static final int MAX_LENGTH = 8192;

    private InboundBrowserUrl() {}

    static URI accepts(String raw) {
        if (raw == null || raw.length() > MAX_LENGTH) return null;
        URI target = BrowserGuard.https(raw);
        if (target == null) return null;
        String host = target.getHost().toLowerCase(Locale.ROOT);
        // Special-use Tor names must never be attempted in the ordinary browser.
        if (host.equals("onion") || host.endsWith(".onion")) return null;
        return target;
    }
}
