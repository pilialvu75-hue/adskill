package dev.aivexus.geckoprobe;

import java.net.URI;

/** One transient, non-persisted undo slot for a verified ordinary page. */
final class RecentlyClosedTab {
    private static final long WINDOW_MS = 60_000L;
    record Entry(String url, boolean mozilla, long when) {}
    private Entry previous;

    void remember(String exact, boolean committed, boolean managed, boolean mozilla, long now) {
        clear();
        if (!committed || managed || !CommittedPublicDocument.ordinaryAddress(exact)
                || !EverydayAddress.allowed(exact)) return;
        var uri = URI.create(exact);
        var host = uri.getHost();
        if ("aivexus.pages.dev".equalsIgnoreCase(host) ||
                "aivexus-pages.cloudflareaccess.com".equalsIgnoreCase(host)) return;
        previous = new Entry(exact, mozilla, now);
    }

    Entry peek(long now) {
        if (previous != null && (now < previous.when() || now - previous.when() >= WINDOW_MS)) clear();
        return previous;
    }

    Entry take(long now) {
        Entry entry = peek(now);
        clear();
        return entry;
    }

    void clear() { previous = null; }
}
