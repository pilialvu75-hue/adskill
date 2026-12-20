package dev.aivexus.adskill;

import android.content.Context;
import java.util.regex.Pattern;

/** Only an explicitly supported public reader route. No generalized URL discovery. */
public final class FavoriteResume {
    private static final Pattern CHAPTER = Pattern.compile(
            "https://manhuaplus\\.com/manga/([a-z][a-z0-9]{0,30}(?:-[a-z0-9]{1,30}){1,8})/chapter-([1-9][0-9]{0,4})(?:[-.]([1-9][0-9]{0,2}))?/?");
    private record Page(String series, int chapter, int part) {}
    private static Page parse(String url) {
        if (url == null || url.length() > 280) return null;
        var match = CHAPTER.matcher(url);
        return match.matches() ? new Page(match.group(1), Integer.parseInt(match.group(2)),
                match.group(3) == null ? 0 : Integer.parseInt(match.group(3))) : null;
    }
    public static boolean supported(String original) { return parse(original) != null; }
    public static boolean next(String from, String to) {
        var a = parse(from); var b = parse(to);
        return a != null && b != null && a.series.equals(b.series)
                && ((b.chapter == a.chapter && b.part == a.part + 1)
                    || (b.chapter == a.chapter + 1 && b.part <= 1));
    }
    /** Bounded progress on deliberate same-series links, including entry into a split chapter. */
    public static boolean autoAdvance(String from, String to) {
        if (next(from, to)) return true;
        var a = parse(from); var b = parse(to);
        return a != null && b != null && a.series.equals(b.series)
                && ((a.part == 0 && b.part > 0 && b.chapter == a.chapter)
                    || (a.part > 0 && b.part == 0 && b.chapter == a.chapter + 2));
    }
    public static boolean sameSeries(String a, String b) {
        var x = parse(a); var y = parse(b);
        return x != null && y != null && x.series.equals(y.series);
    }

    private final android.content.SharedPreferences prefs;
    public FavoriteResume(Context context) {
        prefs = context.getSharedPreferences("selected_favorite_resume_v1", Context.MODE_PRIVATE);
    }
    private static String key(long id) { return "resume_" + id; }
    private static String opt(long id) { return "opt_" + id; }

    /** Manual points have an explicit action and a narrow, readable public route grammar.
     * Consent does not turn an opaque URL, authentication path or random token into a safe point. */
    public static boolean manualPoint(String original, String candidate) {
        if (original == null || candidate == null || original.length() > 350 || candidate.length() > 350) return false;
        try {
            var a = java.net.URI.create(original); var b = java.net.URI.create(candidate);
            if (!safe(a, original) || !safe(b, candidate) || !a.getHost().equals(b.getHost())) return false;
            if (b.getRawPath().equals("/")) return true;
            if (!b.getRawPath().matches("/(?:docs|guide|articles|blog|read|books|manga)(?:/[a-z][a-z0-9]{0,20}(?:-[a-z0-9]{1,16}){1,5}){1,4}/?"))
                return false;
            if (a.getRawPath().equals("/")) return true;
            return a.getRawPath().split("/", 3)[1].equals(b.getRawPath().split("/", 3)[1]);
        } catch (IllegalArgumentException ex) { return false; }
    }

    private static boolean safe(java.net.URI uri, String raw) {
        if (!"https".equals(uri.getScheme()) || uri.getRawUserInfo() != null || uri.getRawQuery() != null
                || uri.getRawFragment() != null || uri.getPort() != -1 || uri.getHost() == null) return false;
        String host = uri.getHost();
        String path = uri.getRawPath();
        if (!host.matches("[a-z][a-z0-9.-]*\\.[a-z]{2,}") || path == null || !path.startsWith("/")
                || !raw.equals("https://" + host + path) || !path.matches("/(?:[a-z0-9-]+/)*[a-z0-9-]*")
                || host.equals("aivexus.pages.dev") || host.endsWith(".cloudflareaccess.com")
                || host.matches(".*\\.(onion|local|localhost|test|invalid|internal|lan|arpa)")
                || host.split("\\.")[0].matches("auth|login|account|accounts|sso|signin")) return false;
        return !path.matches("(?i).*(?:^|[/\\-])(?:auth|login|logout|sign-in|signin|register|accounts?|oauth|sso|private|secret|token|key|invite|shared?|members?|checkout|orders?|admin|profile|preview|access|dashboard|password|passwd|callback|verify|session|reset|recovery|personal|billing|payment|confirm|authorize)(?:[/\\-]|$).*");
    }

    public static boolean safeManualOrigin(String original) {
        try {
            var uri = java.net.URI.create(original);
            return uri.getHost() != null && manualPoint(original, "https://" + uri.getHost() + "/");
        } catch (NullPointerException | IllegalArgumentException ex) { return false; }
    }

    public boolean enabled(long id, String original) {
        return id > 0 && (prefs.getBoolean(opt(id), false) || supported(original) && sameSeries(original, prefs.getString(key(id), null)));
    }
    private static boolean eligiblePoint(String original, String candidate) {
        return supported(original) ? sameSeries(original, candidate) : manualPoint(original, candidate);
    }

    public String destination(long id, String original) {
        String saved = prefs.getString(key(id), null);
        return enabled(id, original) && eligiblePoint(original, saved) ? saved : original;
    }
    public void enableOrReset(long id, String original) {
        if (id > 0) prefs.edit().putBoolean(opt(id), true).remove(key(id)).apply();
    }
    public void disable(long id) { prefs.edit().remove(opt(id)).remove(key(id)).apply(); }
    public boolean saveManual(long id, String original, String current) {
        if (!enabled(id, original) || !eligiblePoint(original, current)) return false;
        prefs.edit().putString(key(id), current).apply();
        return true;
    }
    public void advance(long id, String original, String from, String to) {
        if (enabled(id, original) && destination(id, original).equals(from) && autoAdvance(from, to))
            prefs.edit().putString(key(id), to).apply();
    }
}
