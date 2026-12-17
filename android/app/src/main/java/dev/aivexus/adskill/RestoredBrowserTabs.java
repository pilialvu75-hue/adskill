package dev.aivexus.adskill;

import java.net.URI;
import java.util.ArrayList;
import java.util.List;
import java.util.Locale;
import java.util.Set;
import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

/** Stores only canonical HTTPS site homes, never a document path or WebView state. */
final class RestoredBrowserTabs {
    private static final int MAX_SNAPSHOT = 4096;
    private static final Set<String> AUTH_LABELS = Set.of(
        "login", "signin", "sign-in", "auth", "oauth", "oauth2", "sso", "saml", "oidc",
        "identity", "accounts", "account", "token", "callback", "session", "access"
    );

    record Snapshot(List<String> homes, int selected) {
        Snapshot {
            homes = List.copyOf(homes);
        }
    }

    private RestoredBrowserTabs() {}

    static String fromCommitted(String address) {
        if (address == null || address.length() > 2048) return null;
        URI uri = BrowserGuard.https(address);
        // A query or fragment can be a callback/search/action. Do not retain even its
        // origin through this feature when such a page is the latest document.
        if (uri == null || uri.getRawQuery() != null || uri.getRawFragment() != null) return null;
        if (uri.getPath() != null) {
            for (String segment : uri.getPath().toLowerCase(Locale.ROOT).split("[^a-z0-9-]+"))
                if (AUTH_LABELS.contains(segment)) return null;
        }
        return home(uri);
    }

    static String fromStored(String value) {
        URI uri = BrowserGuard.https(value);
        String canonical = uri == null ? null : home(uri);
        return canonical != null && canonical.equals(value) ? canonical : null;
    }

    private static String home(URI uri) {
        String host = uri.getHost().toLowerCase(Locale.ROOT);
        if (!host.contains(".") || host.length() > 253 || host.endsWith(".onion")
                || host.endsWith(".i2p") || host.chars().allMatch(c -> c == '.' || (c >= '0' && c <= '9')))
            return null;
        for (String label : host.split("\\."))
            if (AUTH_LABELS.contains(label) || label.endsWith("-access") || label.length() > 63) return null;
        int port = uri.getPort();
        return "https://" + host + (port == -1 || port == 443 ? "" : ":" + port) + "/";
    }

    static Snapshot decode(String encoded) {
        if (encoded == null || encoded.length() > MAX_SNAPSHOT) return new Snapshot(List.of(), -1);
        try {
            JSONObject data = new JSONObject(encoded);
            JSONArray values = data.optJSONArray("homes");
            if (values == null || values.length() > BrowserTabs.LIMIT) return new Snapshot(List.of(), -1);
            int rawSelected = data.optInt("selected", -1);
            var homes = new ArrayList<String>();
            int selected = -1;
            for (int i = 0; i < values.length(); i++) {
                Object input = values.opt(i);
                if (!(input instanceof String stored)) continue;
                String home = fromStored(stored);
                if (home == null) continue;
                if (i == rawSelected) selected = homes.size();
                homes.add(home);
            }
            return new Snapshot(homes, selected < 0 && !homes.isEmpty() ? 0 : selected);
        } catch (JSONException malformed) {
            return new Snapshot(List.of(), -1);
        }
    }

    static String encode(List<String> homes, int selected) {
        try {
            JSONArray values = new JSONArray();
            for (String home : homes)
                if (values.length() < BrowserTabs.LIMIT && fromStored(home) != null) values.put(home);
            if (values.length() == 0) return "";
            return new JSONObject().put("homes", values).put("selected", selected).toString();
        } catch (JSONException impossible) {
            return "";
        }
    }
}
