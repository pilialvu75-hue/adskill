package dev.aivexus.adskill;

import java.io.UnsupportedEncodingException;
import java.net.URI;
import java.net.URLEncoder;
import java.util.regex.Pattern;

/** Only URLs and explicitly typed search text; never sends failed URL input to search. */
final class BrowserAddress {
    private static final Pattern WHITESPACE = Pattern.compile("\\s");
    private static final Pattern SCHEME = Pattern.compile("^[a-z][a-z0-9+.-]*:", Pattern.CASE_INSENSITIVE);

    private BrowserAddress() {}

    static String historyUrl(String url, String approvedOrigin) {
        if (url == null || url.length() > 2048) return null;
        URI clean = BrowserGuard.https(url.split("[?#]", 2)[0]);
        if (!BrowserGuard.allowNavigation(approvedOrigin, clean)) return null;
        if ("duckduckgo.com".equalsIgnoreCase(clean.getHost())
                && (clean.getPath().isEmpty() || "/".equals(clean.getPath()))) return null;
        return clean.toASCIIString();
    }

    static URI resolve(String value) {
        String input = value.trim();
        if (input.isEmpty()) return null;
        URI target = BrowserGuard.https(input);
        if (target != null) return target;

        boolean hasWhitespace = WHITESPACE.matcher(input).find();
        if (!hasWhitespace && !input.contains("://")) {
            URI host = BrowserGuard.https("https://" + input);
            if (host != null && (host.getHost().contains(".") || host.getHost().contains(":"))) {
                return host;
            }
        }
        if (input.contains("://") || input.contains("@") || input.contains("/") || input.contains("\\")
                || SCHEME.matcher(input).find() || (!hasWhitespace && input.contains("."))) return null;

        try {
            return BrowserGuard.https("https://duckduckgo.com/?q=" + URLEncoder.encode(input, "UTF-8"));
        } catch (UnsupportedEncodingException impossible) {
            throw new AssertionError(impossible);
        }
    }
}
