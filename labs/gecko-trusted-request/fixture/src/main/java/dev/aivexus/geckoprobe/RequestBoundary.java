package dev.aivexus.geckoprobe;

import java.net.URI;
import java.util.Objects;

/** Synchronous policy seam. Missing or stale evidence never creates a block. */
final class RequestBoundary {
    enum Kind { SCRIPT, IMAGE, STYLESHEET }
    record Request(String target, String document, String initiator, Kind kind,
                   String method, int tab, int frame, int parent, boolean externalOrPrivate,
                   boolean redirected) {}
    record Approved(String document, int tab, boolean privateSession, boolean enabled) {}
    record Input(String source, String target, Kind kind, Approved grant) {}
    private volatile Approved approved;
    private volatile boolean ready;
    private final boolean allowExactLocalFixturePorts;

    RequestBoundary(boolean allowExactLocalFixturePorts) {
        this.allowExactLocalFixturePorts = allowExactLocalFixturePorts;
    }

    void ready(boolean value) {
        ready = value;
        if (!value) approved = null;
    }
    void authorize(Approved a) {
        approved = ready && a != null && a.enabled && !a.privateSession && a.tab >= 0
            && normalized(a.document) != null ? a : null;
    }
    void invalidate() { approved = null; }

    Input forMatcher(Request r) {
        var a = approved;
        if (!ready || a == null || r == null || r.externalOrPrivate || r.redirected
                || r.kind == null || !"GET".equals(r.method) || r.tab != a.tab
                || r.frame != 0 || r.parent != -1) return null;
        URI doc = normalized(r.document);
        URI source = normalized(r.initiator);
        URI target = normalized(r.target);
        if (doc == null || source == null || target == null || !doc.equals(source)
                || !doc.equals(normalized(a.document))
                || (Objects.equals(doc.getHost(), target.getHost()) && port(doc) == port(target)))
            return null;
        return approved == a && ready
            ? new Input(source.toASCIIString(), target.toASCIIString(), r.kind, a) : null;
    }

    boolean current(Input input) { return ready && input != null && approved == input.grant; }

    private URI normalized(String raw) {
        if (raw == null || raw.length() > 4096 || !raw.startsWith("https://")
                || raw.chars().anyMatch(c -> c < 33 || c > 126)) return null;
        try {
            var u = URI.create(raw).normalize();
            if (u.getHost() == null || u.getRawUserInfo() != null || u.getRawQuery() != null
                    || u.getRawFragment() != null) return null;
            boolean local = "localhost".equalsIgnoreCase(u.getHost());
            if (local) return allowExactLocalFixturePorts && (port(u) == 18443 || port(u) == 18444) ? u : null;
            return port(u) == 443 ? u : null;
        } catch (IllegalArgumentException ex) { return null; }
    }

    private static int port(URI u) { return u.getPort() < 0 ? 443 : u.getPort(); }
}
