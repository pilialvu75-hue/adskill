package dev.aivexus.adskill;

import java.net.URI;
import java.net.URLDecoder;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.HashSet;
import java.util.Locale;
import java.util.Set;

/** A user-requested clipboard copy only. Never used for navigation, storage or redirects. */
final class CleanCopyLink {
    private static final Set<String> MARKETING_KEYS = new HashSet<>(Arrays.asList(
        "utm_source", "utm_medium", "utm_campaign", "utm_content", "utm_term", "utm_id",
        "gclid", "dclid", "fbclid", "msclkid"
    ));
    private static final Set<String> SENSITIVE_KEYS = new HashSet<>(Arrays.asList(
        "code", "state", "nonce", "token", "access_token", "id_token", "refresh_token",
        "auth_token", "authtoken", "authorization", "cf_authorization", "oauth_token", "samlrequest",
        "samlresponse", "relaystate", "ticket", "session", "sessionid", "sid", "password",
        "jwt", "sig", "signature"
    ));

    private CleanCopyLink() {}

    static String forVisiblePage(String raw, String approvedOrigin) {
        if (raw == null || raw.length() > 2048) return null;
        URI page = BrowserGuard.https(raw);
        if (!BrowserGuard.allowNavigation(approvedOrigin, page)) return null;

        String query = page.getRawQuery();
        String fragment = page.getRawFragment();
        if (containsSensitiveKey(query) || containsSensitiveKey(fragment)) return null;
        if (query == null || query.isEmpty()) return raw;

        // Only classify parameter names. Keep the original escaped spelling/order of
        // every retained parameter, the path and the anchor. Never rebuild a URI from
        // its decoded pieces, and never rewrite the page itself.
        var retained = new ArrayList<String>();
        boolean removed = false;
        for (String part : query.split("&", -1)) {
            if (MARKETING_KEYS.contains(key(part))) removed = true;
            else retained.add(part);
        }
        if (!removed) return raw;
        int queryStart = raw.indexOf('?');
        int hashStart = raw.indexOf('#', queryStart);
        String anchor = hashStart < 0 ? "" : raw.substring(hashStart);
        return raw.substring(0, queryStart)
            + (retained.isEmpty() ? "" : "?" + String.join("&", retained))
            + anchor;
    }

    private static boolean containsSensitiveKey(String query) {
        if (query == null) return false;
        // A SPA fragment can be #/callback?access_token=...; do not strip
        // or copy recognized credentials, including encoded parameter names.
        for (String part : query.split("[&?;]", -1)) {
            String name = key(part);
            if (SENSITIVE_KEYS.contains(name) || name.startsWith("x-amz-")
                    || name.startsWith("x-goog-")) return true;
        }
        return false;
    }

    private static String key(String part) {
        int separator = part.indexOf('=');
        String rawKey = separator < 0 ? part : part.substring(0, separator);
        try {
            return URLDecoder.decode(rawKey, StandardCharsets.UTF_8.name()).toLowerCase(Locale.ROOT);
        } catch (java.io.UnsupportedEncodingException impossible) {
            throw new AssertionError(impossible);
        } catch (IllegalArgumentException malformed) {
            return "";
        }
    }
}
