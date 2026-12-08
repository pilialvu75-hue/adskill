package dev.aivexus.adskill;

import android.content.Context;
import android.content.SharedPreferences;

import org.json.JSONArray;
import org.json.JSONException;

import java.net.URI;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.util.Locale;
import java.util.Set;

final class ReaderOverlayRules {
    private static final String STORE = "reader_overlay_rules";
    private static final int MAX_RULES = 24;
    private static final int MAX_SCOPES = 48;
    private static final Set<String> TAGS = Set.of("DIV", "ASIDE", "IFRAME", "INS", "SECTION");
    private final SharedPreferences preferences;

    ReaderOverlayRules(Context context) {
        preferences = context.getSharedPreferences(STORE, Context.MODE_PRIVATE);
    }

    static String pageOrigin(URI page) {
        return "https://" + page.getHost().toLowerCase(Locale.ROOT) +
            (page.getPort() < 0 || page.getPort() == 443 ? "" : ":" + page.getPort());
    }

    static String pagePath(URI page) {
        String path = page.getRawPath();
        return path == null || path.isEmpty() ? "/" : path;
    }

    // Ordinary pages match exactly. Numbered chapter siblings share their directory,
    // never a different series. Ignore queries/fragments and decline opaque paths.
    static String scope(URI page) {
        String path = pagePath(page);
        if (!path.matches("/[A-Za-z0-9._~/-]{0,255}") || path.contains("//") ||
            path.matches(".*/\\.{1,2}(?:/.*)?")) return null;
        return path.replaceFirst("^(.+)/chapter[-_][0-9][0-9A-Za-z._-]{0,23}/?$", "$1/chapter-*");
    }

    JSONArray read(URI page) {
        String scope = scope(page);
        if (scope == null) return new JSONArray();
        try {
            JSONArray raw = new JSONArray(preferences.getString(key(page, scope), "[]"));
            JSONArray rules = new JSONArray();
            for (int i = 0; i < Math.min(raw.length(), MAX_RULES); i++) {
                JSONArray rule = raw.optJSONArray(i);
                if (valid(rule)) rules.put(rule);
            }
            return rules;
        } catch (JSONException | ClassCastException ignored) {
            return new JSONArray();
        }
    }

    boolean remember(URI page, JSONArray rule) {
        String scope = scope(page);
        if (scope == null || !valid(rule)) return false;
        String key = key(page, scope);
        JSONArray rules = read(page);
        for (int i = 0; i < rules.length(); i++) {
            if (rules.optJSONArray(i).toString().equals(rule.toString())) return true;
        }
        if (rules.length() >= MAX_RULES ||
            (!preferences.contains(key) && preferences.getAll().size() >= MAX_SCOPES)) return false;
        preferences.edit().putString(key, rules.put(rule).toString()).apply();
        return true;
    }

    void resetSite(URI page) {
        String prefix = pageOrigin(page) + "|";
        SharedPreferences.Editor edit = preferences.edit();
        for (String key : preferences.getAll().keySet()) if (key.startsWith(prefix)) edit.remove(key);
        edit.apply();
    }

    private static String key(URI page, String scope) {
        try {
            byte[] digest = MessageDigest.getInstance("SHA-256")
                .digest(scope.getBytes(StandardCharsets.UTF_8));
            // Do not retain the complete URL even on-device.
            return pageOrigin(page) + "|" +
                android.util.Base64.encodeToString(digest, android.util.Base64.NO_WRAP);
        } catch (NoSuchAlgorithmException impossible) {
            throw new IllegalStateException(impossible);
        }
    }

    static boolean valid(JSONArray rule) {
        if (rule == null || rule.length() != 4) return false;
        for (int i = 0; i < 4; i++) if (!(rule.opt(i) instanceof String)) return false;
        String token = rule.optString(3);
        return TAGS.contains(rule.optString(0)) && Set.of("fixed", "sticky").contains(rule.optString(1))
            && Set.of("id", "class").contains(rule.optString(2))
            && token.matches("[a-zA-Z][a-zA-Z0-9_-]{7,63}")
            && token.matches("(?i)(?:dadanews|(?:.*[-_])?(?:ads?|banner|popup|overlay|sponsor)(?:[-_].*)?)")
            && !token.matches("(?i)advertisement|advertising|floating|sticky|banner|overlay|popup|ad[-_](?:banner|overlay|popup)")
            && !token.matches("(?i)(?:.*[-_])?(?:login|cookie|consent|navigation|reader|header|footer|modal|paywall|accessibility|player|controls?|toolbar)(?:[-_].*)?");
    }
}
