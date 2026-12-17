package dev.aivexus.geckoprobe;

import java.net.URI;
import java.util.Locale;
import java.util.LinkedHashSet;

/** Per-session HTTPS admission. No trust, interception or cookie changes. UI thread only. */
final class HttpsNavigation {
    enum Decision { ALLOW, DENY, PROMPT }
    record Site(String origin, String raw) {}
    private final boolean fixtureOnly;
    private final LinkedHashSet<String> history = new LinkedHashSet<>();
    private String exactDirect;
    private long historyDeadline;
    private String exactHistory;

    HttpsNavigation(boolean fixtureOnly) { this.fixtureOnly = fixtureOnly; }

    Site parse(String raw) {
        if (raw == null || raw.length() > 8192 || !raw.startsWith("https://")
                || raw.indexOf('\\') >= 0 || raw.chars().anyMatch(c -> c <= 32 || c >= 127)) return null;
        try {
            URI url = URI.create(raw);
            if (url.getHost() == null || url.getRawUserInfo() != null) return null;
            String host = url.getHost().toLowerCase(Locale.ROOT);
            int port = url.getPort();
            if (port == 0 || port > 65535 || host.endsWith(".")) return null;
            if (fixtureOnly && !(host.equals("localhost") && port == 18443)
                    && !(host.equals("127.0.0.1") && port == 18444)) return null;
            return new Site("https://" + host + (port == -1 || port == 443 ? "" : ":" + port), raw);
        } catch (IllegalArgumentException e) { return null; }
    }

    void direct(String url) {
        exactDirect = url;
        historyDeadline = 0;
        exactHistory = null;
    }

    boolean historyGesture(String target) {
        exactDirect = null;
        exactHistory = history.contains(target) ? target : null;
        historyDeadline = exactHistory == null ? 0 : System.nanoTime() + 2_000_000_000L;
        return exactHistory != null;
    }

    Decision decide(String raw, String current, String trigger, boolean direct,
                    boolean redirect, boolean userGesture, boolean newWindow) {
        long deadline = historyDeadline;
        historyDeadline = 0;
        String adjacent = exactHistory;
        exactHistory = null;
        String exact = exactDirect;
        exactDirect = null;
        var next = parse(raw);
        var now = parse(current);
        if (next == null || newWindow) return Decision.DENY;
        if (direct && !redirect && raw.equals(exact)) return Decision.ALLOW;
        if (now == null) return Decision.DENY;
        if (next.origin.equals(now.origin)) return Decision.ALLOW;
        if (redirect) return Decision.DENY;
        if (deadline != 0 && System.nanoTime() - deadline <= 0 && raw.equals(adjacent))
            return Decision.ALLOW;
        var causedBy = parse(trigger);
        // Do not replay query data or a fragment from an untrusted page as a new GET.
        URI uri = URI.create(raw);
        if (!direct && userGesture && causedBy != null && causedBy.origin.equals(now.origin)
                && uri.getRawQuery() == null && uri.getRawFragment() == null) return Decision.PROMPT;
        return Decision.DENY;
    }

    void committed(String url) {
        if (parse(url) != null) {
            history.add(url);
            while (history.size() > 100) history.remove(history.iterator().next());
        }
    }
}
