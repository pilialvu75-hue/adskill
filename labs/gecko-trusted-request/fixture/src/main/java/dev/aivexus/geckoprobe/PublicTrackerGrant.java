package dev.aivexus.geckoprobe;

import java.net.URI;
import java.util.Set;

/** Opt-in narrow tracker policy. The renderer adapter must supply browser-authenticated metadata. */
final class PublicTrackerGrant {
    record Commit(Object session, long generation, int tab, String documentId, String document, boolean ordinary) {}
    record Event(int tab, String documentId, String document, String initiator, String target,
                 String method, String resource, int frame, int parent, boolean privateOrUnknown, boolean redirectOrUnknown) {}
    record Input(String target, String source, Commit commit) {}
    private static final Set<String> GOOGLE_COLLECTORS = Set.of(
          "www.google-analytics.com", "region1.google-analytics.com", "google-analytics.com", "ssl.google-analytics.com");
    private final Object session;
    private volatile Commit current;
    private volatile String enabledOrigin;

    PublicTrackerGrant(Object session) { this.session = java.util.Objects.requireNonNull(session); }

    void committed(Commit commit) {
        current = null;
        if (commit == null || commit.session() != session || commit.generation() < 1
                || !commit.ordinary() || commit.tab() < 0 || !documentId(commit.documentId())
                || !CommittedPublicDocument.ordinaryAddress(commit.document())) return;
        current = commit;
    }

    boolean enable(Object visibleSession, Commit expected) {
        if (visibleSession != session || expected == null || current != expected) return false;
        var url = new HttpsNavigation(false).parse(expected.document());
        if (url == null) return false;
        enabledOrigin = url.origin();
        return true;
    }
    void revoke() { current = null; enabledOrigin = null; }
    void navigationChanged() { current = null; }
    boolean current(Object visible, Input input) {
        return visible == session && input != null && input.commit() == current && enabledOrigin != null;
    }
    Input admit(Object visible, Event e) {
        var approved = current;
        String origin = enabledOrigin;
        if (visible != session || approved == null || origin == null || e == null
                || e.redirectOrUnknown() || e.privateOrUnknown() || e.tab() != approved.tab()
                || e.frame() != 0 || e.parent() != -1 || !"image".equals(e.resource()) || !"GET".equals(e.method())
                || !approved.documentId().equals(e.documentId())
                || !approved.document().equals(e.document()) || !approved.document().equals(e.initiator())) return null;
        var source = new HttpsNavigation(false).parse(e.document());
        if (source == null || !origin.equals(source.origin())) return null;
        String target = endpoint(e.target());
        if (target == null || origin.equals("https://" + URI.create(target).getHost())) return null;
        return current == approved && origin.equals(enabledOrigin) ? new Input(target, e.document(), approved) : null;
    }
    private static String endpoint(String value) {
        var parsed = new HttpsNavigation(false).parse(value);
        if (parsed == null) return null;
        var uri = URI.create(parsed.raw());
        if ((uri.getPort() != -1 && uri.getPort() != 443) || uri.getRawFragment() != null) return null;
        String host = uri.getHost().toLowerCase(java.util.Locale.ROOT), path = uri.getRawPath();
        if (!(GOOGLE_COLLECTORS.contains(host) && "/collect".equals(path))
                && !("bat.bing.com".equals(host) && "/action/0".equals(path))) return null;
        // Query values never cross JNI; rules match only an exact documented endpoint.
        return "https://" + host + path;
    }
    private static boolean documentId(String id) {
        return id != null && id.matches("[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}");
    }
}
