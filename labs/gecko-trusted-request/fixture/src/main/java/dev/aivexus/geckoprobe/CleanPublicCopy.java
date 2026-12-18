package dev.aivexus.geckoprobe;

import java.net.URI;

// Explicit copy only. Never copies query/fragment/credentials or creates a network request.
final class CleanPublicCopy {
    static String sanitize(String raw) {
        var parsed = new HttpsNavigation(false).parse(raw);
        if (parsed == null) return null;
        var path = URI.create(parsed.raw()).getRawPath();
        if (path == null || path.isEmpty()) path = "/";
        String clean = parsed.origin() + path;
        return CommittedPublicDocument.ordinaryAddress(clean) && EverydayAddress.allowed(clean) ? clean : null;
    }
}
