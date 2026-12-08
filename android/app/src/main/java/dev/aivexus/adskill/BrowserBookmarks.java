package dev.aivexus.adskill;

import java.net.URI;
import java.util.ArrayList;
import java.util.LinkedHashSet;
import java.util.List;

/** Shared pure URL and legacy-format rules for the local bookmarks database. */
final class BrowserBookmarks {
    private static final int MAX_INPUT_LENGTH = 16_384;
    private BrowserBookmarks() {}

    static String validated(String input) {
        if (input == null || input.length() > MAX_INPUT_LENGTH) return null;
        return asHttps(input.trim());
    }

    private static String asHttps(String input) {
        URI uri = BrowserGuard.https(input);
        return uri == null ? null : uri.toASCIIString();
    }

    /** The old preferences stored already escaped URLs, newest first. */
    static List<String> legacyNewestFirst(String stored) {
        LinkedHashSet<String> unique = new LinkedHashSet<>();
        if (stored != null && !stored.isEmpty()) {
            for (String line : stored.split("\n")) {
                String url = asHttps(line.trim());
                if (url != null) unique.add(url);
            }
        }
        return new ArrayList<>(unique);
    }
}
