package dev.aivexus.geckoprobe;

import java.net.URI;
import java.net.URLEncoder;
import java.nio.charset.StandardCharsets;

final class EverydayAddress {
    record Destination(String url, boolean search) {}
    static Destination resolve(String input) {
        if (input == null || input.length() > 2048) return null;
        String text = input.strip();
        if (text.isEmpty() || text.chars().anyMatch(Character::isISOControl)) return null;
        if (text.matches("(?i)^https://.*")) {
            String canonical = "https://" + text.substring(8);
            return allowed(canonical) ? new Destination(canonical, false) : null;
        }
        if (text.matches("(?i)^[a-z][a-z0-9+.-]*:.*") && !text.matches("^[a-zA-Z0-9.-]+:[0-9]+(?:/.*)?$"))
            return null;
        if (!text.contains(" ") && text.matches("(?i)^[a-z0-9-]+(?:\\.[a-z0-9-]+)+(?::[0-9]+)?(?:[/?#].*)?$")) {
            String url = "https://" + text;
            return allowed(url) ? new Destination(url, false) : null;
        }
        return new Destination("https://duckduckgo.com/?q=" + URLEncoder.encode(text, StandardCharsets.UTF_8), true);
    }
    static boolean allowed(String url) {
        var parsed = new HttpsNavigation(false).parse(url);
        if (parsed == null) return false;
        var host = URI.create(parsed.raw()).getHost().toLowerCase(java.util.Locale.ROOT);
        return host.contains(".") && !host.matches("[0-9.]+") && !host.endsWith(".onion")
                && !host.endsWith(".local") && !host.endsWith(".localhost") && !host.endsWith(".internal");
    }
}
