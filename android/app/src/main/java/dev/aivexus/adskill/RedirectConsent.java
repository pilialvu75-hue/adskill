package dev.aivexus.adskill;

import java.net.URI;

/** Ephemeral foreground navigation state; never persisted or shared between tabs. */
final class RedirectConsent {
    static final long FLOW_MS = 10 * 60_000L;
    static final long OFFER_MS = 60_000L;
    static final int MAX_HOPS = 3;

    static boolean eligible(boolean mainFrame, boolean redirected, String method, URI target) {
        return mainFrame && redirected && "GET".equals(method) && safe(target);
    }

    private static boolean safe(URI uri) {
        if (uri == null) return false;
        String raw = uri.toASCIIString();
        return raw.length() <= 8192 && BrowserGuard.https(raw) != null
            && !uri.getRawAuthority().endsWith(":");
    }

    static String publicUrl(URI uri) {
        return safe(uri) ? uri.toASCIIString().split("[?#]", 2)[0] : null;
    }

    private static String path(URI uri) {
        String path = uri.getRawPath();
        return path == null || path.isEmpty() ? "/" : path;
    }

    static final class Flow {
        final URI original;
        final long started;
        final int approvedHops;

        Flow(URI source, long started, int approvedHops) {
            // Store only the public original address; keep the IdP URL solely in the current offer.
            this.original = URI.create(publicUrl(source));
            this.started = started;
            this.approvedHops = approvedHops;
        }

        boolean live(long now) { return now >= started && now - started < FLOW_MS; }
        boolean canContinue(long now) { return live(now) && approvedHops < MAX_HOPS; }

        boolean returnsTo(URI target, long now) {
            return live(now) && safe(target)
                && BrowserGuard.origin(original).equals(BrowserGuard.origin(target))
                && path(original).equals(path(target));
        }

        Flow next() { return new Flow(original, started, approvedHops + 1); }
    }

    static final class Offer {
        final URI target;
        final long created;
        final long navigation;

        Offer(URI target, long created, long navigation) {
            this.target = target;
            this.created = created;
            this.navigation = navigation;
        }

        boolean valid(long now, long currentNavigation) {
            return now >= created && now - created < OFFER_MS && currentNavigation == navigation;
        }
    }
}
