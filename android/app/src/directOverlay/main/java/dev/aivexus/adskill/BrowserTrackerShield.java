package dev.aivexus.adskill;

import java.net.URI;
import java.util.Locale;
import java.util.concurrent.atomic.AtomicInteger;

/** Small, locally maintained allow-to-block policy for documented analytics collectors. */
final class BrowserTrackerShield {
    final String origin;
    final boolean enabled;
    private final AtomicInteger blocked = new AtomicInteger();

    BrowserTrackerShield(String origin, boolean enabled) {
        this.origin = origin;
        this.enabled = enabled;
    }

    /** Counts intercepted HTTP requests, not unique trackers or prevented data transfers. */
    int count() { return blocked.get(); }

    boolean intercept(URI target, boolean mainFrame) {
        return intercept(target, mainFrame, "GET");
    }

    boolean intercept(URI target, boolean mainFrame, String method) {
        if (!enabled || origin == null || mainFrame || target == null
                || BrowserGuard.allowNavigation(origin, target)
                || !isTrackerCollector(target, method)) return false;
        blocked.getAndUpdate(value -> value == Integer.MAX_VALUE ? value : value + 1);
        return true;
    }

    private static boolean isTrackerCollector(URI target, String method) {
        var safe = BrowserGuard.https(target.toASCIIString());
        if (safe == null) return false;
        String host = safe.getHost().toLowerCase(Locale.ROOT);
        String path = safe.getRawPath();
        if (path == null) return false;
        return switch (host) {
            case "www.google-analytics.com", "region1.google-analytics.com",
                    "google-analytics.com", "ssl.google-analytics.com" ->
                switch (path) {
                    case "/collect", "/g/collect", "/j/collect", "/r/collect", "/mp/collect" -> true;
                    default -> false;
                };
            // Exact documented Clarity session analytics endpoint only. Do not
            // block other paths, methods, non-default ports or the script CDN.
            case "www.clarity.ms" -> "POST".equals(method) && path.equals("/collect")
                && (safe.getPort() == -1 || safe.getPort() == 443);
            case "bat.bing.com" -> path.equals("/action/0") || path.startsWith("/p/action/");
            default -> false;
        };
    }
}
