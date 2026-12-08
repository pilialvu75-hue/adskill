package dev.aivexus.adskill;

import java.net.URI;
import java.util.ArrayList;
import java.util.LinkedHashSet;
import java.util.List;

/** Ordered, bounded, local collection. No clipboard, Android, or network dependencies. */
final class BrowserBookmarks {
    static final int LIMIT = 50;
    private static final int MAX_LINK_LENGTH = 16_384;
    private final List<String> links;

    enum SaveResult { SAVED, DUPLICATE, INVALID, FULL }

    BrowserBookmarks(String stored) {
        LinkedHashSet<String> unique = new LinkedHashSet<>();
        if (stored != null && !stored.isEmpty()) {
            for (String line : stored.split("\n")) {
                String url = validated(line);
                if (url != null) unique.add(url);
                if (unique.size() == LIMIT) break;
            }
        }
        links = new ArrayList<>(unique);
    }

    private static String validated(String input) {
        if (input == null || input.length() > MAX_LINK_LENGTH) return null;
        URI uri = BrowserGuard.https(input.trim());
        return uri == null ? null : uri.toASCIIString();
    }

    SaveResult save(String input) {
        String url = validated(input);
        if (url == null) return SaveResult.INVALID;
        if (links.contains(url)) return SaveResult.DUPLICATE;
        if (links.size() == LIMIT) return SaveResult.FULL;
        links.add(0, url);
        return SaveResult.SAVED;
    }

    List<String> links() { return new ArrayList<>(links); }

    boolean remove(String url) { return links.remove(url); }

    String serialize() { return String.join("\n", links); }
}
