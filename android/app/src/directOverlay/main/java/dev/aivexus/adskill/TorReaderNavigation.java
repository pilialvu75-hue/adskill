package dev.aivexus.adskill;

import java.net.URI;
import java.util.ArrayDeque;

/** Small volatile back stack and a strict gate for links received from the network. */
final class TorReaderNavigation<T> {
    private static final int LIMIT = 4;
    private final ArrayDeque<T> previous = new ArrayDeque<>();
    private T current;

    T current() { return current; }
    boolean canBack() { return !previous.isEmpty(); }
    void visit(T page) {
        if (current != null) {
            if (previous.size() >= LIMIT) previous.removeFirst();
            previous.addLast(current);
        }
        current = page;
    }
    T back() {
        if (previous.isEmpty()) return null;
        current = previous.removeLast();
        return current;
    }
    void clear() { current = null; previous.clear(); }

    static String address(TorReaderClient.Target target) {
        return (target.tls() ? "https://" : "http://") + target.host() + target.path();
    }
    static boolean sameOrigin(TorReaderClient.Target a, TorReaderClient.Target b) {
        return a.tls() == b.tls() && a.port() == b.port() && a.host().equals(b.host());
    }
    static TorReaderClient.Target link(TorReaderClient.Target base, String raw) {
        if (base == null || raw == null || raw.isEmpty() || raw.length() > 2048) return null;
        try {
            var link = URI.create(raw);
            if (link.getRawQuery() != null || link.getRawFragment() != null) return null;
            return TorReaderClient.target(URI.create(address(base)).resolve(link).normalize().toASCIIString());
        } catch (IllegalArgumentException ex) { return null; }
    }
}
