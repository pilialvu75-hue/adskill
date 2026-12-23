package dev.aivexus.geckoprobe;

import java.util.Collection;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Set;
import java.util.regex.Pattern;

/** Native, in-memory membership only. Participant IDs are browser-local serials, not URLs or account IDs. */
final class NexusGroup {
    enum Kind { TEXT, PUBLIC_LINK }
    record Preview(int recipient, Kind kind, String payload, long revision) {}
    private static final int MAX_TABS = 4;
    private static final int MAX_TEXT = 2000;
    private static final Pattern OBVIOUS_SECRET = Pattern.compile(
            "(?is)(?:-----BEGIN [^-]+PRIVATE KEY-----|\\bgh[pousr]_[A-Za-z0-9_]{12,}|\\bgithub_pat_[A-Za-z0-9_]{12,}|\\bsk-[A-Za-z0-9_-]{12,}|(?:authorization|cookie|api[_ -]?key|password|token)\\s*[:=]\\s*[^\\s]+|\\bBearer\\s+[^\\s]+)");
    private final Set<Integer> participants = new LinkedHashSet<>();
    private long revision;

    List<Integer> participants(Collection<Integer> live) {
        if (participants.retainAll(live)) revision++;
        return java.util.Collections.unmodifiableList(new java.util.ArrayList<>(participants));
    }

    boolean select(Collection<Integer> requested, Collection<Integer> live) {
        var next = new LinkedHashSet<>(requested);
        if (next.size() > MAX_TABS || next.contains(null)
                || next.stream().anyMatch(id -> id <= 0) || !live.containsAll(next)) return false;
        if (!participants.equals(next)) {
            participants.clear();
            participants.addAll(next);
            revision++;
        }
        return true;
    }

    void forget(int closed) { if (participants.remove(closed)) revision++; }
    void clear() { if (!participants.isEmpty()) { participants.clear(); revision++; } }

    Preview preview(int recipient, Kind kind, String manuallyEntered, Collection<Integer> live) {
        if (!participants(live).contains(recipient) || kind == null || manuallyEntered == null
                || manuallyEntered.length() > MAX_TEXT || manuallyEntered.trim().isEmpty()
                || manuallyEntered.chars().anyMatch(c -> Character.isISOControl(c)
                    && c != '\n' && c != '\r' && c != '\t')
                || OBVIOUS_SECRET.matcher(manuallyEntered).find()) return null;

        String payload = manuallyEntered;
        if (kind == Kind.PUBLIC_LINK) {
            payload = CleanPublicCopy.sanitize(manuallyEntered.trim());
            if (payload == null || OBVIOUS_SECRET.matcher(payload).find()) return null;
            // Do not create a shareable locator for our own managed private Access or login surface.
            var site = new HttpsNavigation().parse(payload);
            if (site == null || site.origin().equals("https://aivexus.pages.dev")
                    || site.origin().endsWith(".aivexus.pages.dev")
                    || site.origin().endsWith(".cloudflareaccess.com")) return null;
        }
        return new Preview(recipient, kind, payload, revision);
    }

    boolean stillCurrent(Preview preview, Collection<Integer> live) {
        return preview != null && participants(live).contains(preview.recipient())
                && preview.revision() == revision;
    }
}
