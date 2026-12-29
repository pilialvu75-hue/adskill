package dev.aivexus.adskill;

import android.content.Context;
import java.util.regex.Pattern;

/** Only an explicitly supported public reader route. No generalized URL discovery. */
public final class FavoriteResume {
    private static final Pattern CHAPTER = Pattern.compile(
            "/manga/([a-z][a-z0-9]{0,30}(?:-[a-z0-9]{1,30}){1,8})/chapter-([1-9][0-9]{0,4})(?:[-.]([1-9][0-9]{0,2}))?/?");
    private record Page(String host, String series, int chapter, int part) {}
    private static Page parse(String url) {
        if (url == null || url.length() > 350 || !url.equals(SavedHomeShortcut.page(url))) return null;
        try {
            var uri = java.net.URI.create(url);
            String host = uri.getHost();
            if (host == null || !host.matches("[a-z][a-z0-9.-]*\\.[a-z]{2,}")
                    || host.matches(".*\\.(onion|local|localhost|test|invalid|internal|lan|arpa)")
                    || host.equals("aivexus.pages.dev") || host.equals("cloudflareaccess.com") || host.endsWith(".cloudflareaccess.com")
                    || uri.getRawUserInfo() != null || uri.getRawQuery() != null || uri.getRawFragment() != null
                    || uri.getPort() != -1) return null;
            var match = CHAPTER.matcher(uri.getRawPath());
            return match.matches() ? new Page(host, match.group(1), Integer.parseInt(match.group(2)),
                    match.group(3) == null ? 0 : Integer.parseInt(match.group(3))) : null;
        } catch (IllegalArgumentException ex) { return null; }
    }
    private static boolean same(Page a, Page b) {
        return a != null && b != null && a.host.equals(b.host) && a.series.equals(b.series);
    }
    /** Exact public host and series prefix for bounded indexed local bookmark lookup. */
    static String seriesPrefix(String url) {
        var p = parse(url);
        return p == null ? null : "https://" + p.host + "/manga/" + p.series + "/chapter-";
    }
    public static boolean supported(String original) { return parse(original) != null; }
    /** Existing valid saved chapter is a series anchor only after explicit manual saving.
     * Merely opening a generic favorite or following a link must never acquire a series. */
    public static String readingAnchor(String original, String first) {
        if (supported(original)) return original;
        // A generic favorite must be the exact safe origin root. Other
        // existing manual-reader routes remain manual-only.
        return supported(first) && manualPoint(original, first)
                && "/".equals(java.net.URI.create(original).getRawPath()) ? first : null;
    }
    public static boolean next(String from, String to) {
        var a = parse(from); var b = parse(to);
        return same(a, b)
                && ((b.chapter == a.chapter && b.part == a.part + 1)
                    || (b.chapter == a.chapter + 1 && b.part <= 1));
    }
    /** Bounded progress on deliberate same-series links, including entry into a split chapter.
     * ManhuaPlus publishes adjacent numbered halves .1 and .6; recognize only this fixed pair
     * on its exact public host, never arbitrary part jumps or a mirror change. */
    public static boolean autoAdvance(String from, String to) {
        if (next(from, to)) return true;
        var a = parse(from); var b = parse(to);
        return same(a, b)
                && ((a.part == 0 && b.part > 0 && b.chapter == a.chapter)
                    || (b.part == 0 && b.chapter == a.chapter + 2)
                    || (a.chapter == b.chapter && a.part == 1 && b.part == 6
                        && (a.host.equals("manhuaplus.com") || a.host.equals("manhuaplus.top")
                            || a.host.equals("www.manhuaplus.com") || a.host.equals("www.manhuaplus.top"))));
    }
    public static boolean sameSeries(String a, String b) {
        var x = parse(a); var y = parse(b);
        return same(x, y);
    }

    /**
     * Per-tab lease, created only by explicitly opening an enabled saved item.
     * Renderer owns proof of foreground user gesture, committed document and navigation.
     * This state never discovers a favorite, writes cross-origin, or tracks a new tab.
     */
    public static final class ReadingSession {
        public final long id;
        public final String original, first;
        private final boolean automatic;
        private final String automaticAnchor;
        private String committed, pending;
        private boolean pendingAuto;
        public ReadingSession(long id, String original, String first) {
            this.id = id; this.original = original; this.first = first;
            this.automatic = supported(original);
            this.automaticAnchor = readingAnchor(original, first);
        }
        public boolean initialRequest(String to, boolean direct) {
            if (direct && committed == null && first.equals(to) && (pending == null || pending.equals(to))) {
                pending = to; return true;
            }
            return false;
        }
        public boolean nextRequest(String from, String to, boolean deliberate) {
            if (!deliberate || pending != null || committed == null || !committed.equals(from)
                    || !(automatic ? sameSeries(original, to) : manualPoint(original, to))) return false;
            pendingAuto = automaticAnchor != null && sameSeries(automaticAnchor, to)
                    && autoAdvance(committed, to);
            pending = to;
            return true;
        }
        /** WebView sometimes omits the initial shouldOverride callback for loadUrl. */
        public boolean acceptsStart(String actual) {
            return initialRequest(actual, true) || actual != null && actual.equals(pending);
        }
        public boolean expects(String actual) {
            return actual != null && (actual.equals(committed) || actual.equals(pending)
                    || committed == null && actual.equals(first));
        }
        public boolean current(String actual) {
            return actual != null && pending == null && actual.equals(committed);
        }
        public boolean commit(FavoriteResume store, String actual) {
            if (!store.enabled(id, original)) return false;
            if (committed == null && first.equals(actual) && (pending == null || actual.equals(pending))) {
                committed = actual; pending = null; return true;
            }
            if (pending == null && actual != null && actual.equals(committed)) return true;
            if (pending == null || !pending.equals(actual) || committed == null) return false;
            if (pendingAuto) store.advance(id, original, committed, actual);
            pendingAuto = false; committed = actual; pending = null;
            return true;
        }
        public boolean save(FavoriteResume store, String actual) {
            return current(actual) && store.saveManual(id, original, actual);
        }
    }

    /** Activity resume may revisit only an already settled native document. */
    static boolean hasExactCommitReceipt(String current, String visible, String finished) {
        return current != null && current.equals(visible) && current.equals(finished);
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
            boolean root = "/".equals(a.getRawPath());
            // Only a safe explicit origin-root bookmark may use the existing
            // exact reader grammar (including dotted split chapters). Keep
            // every generic manual-path and private-address check below.
            boolean exactRootChapter = root && b.getRawPath() != null
                    && b.getRawPath().contains(".") && parse(candidate) != null;
            if (!safe(a, original, false) || !safe(b, candidate, exactRootChapter)
                    || !a.getHost().equals(b.getHost())) return false;
            if (exactRootChapter || b.getRawPath().equals("/")) return true;
            if (!b.getRawPath().matches("/(?:docs|guide|articles|blog|read|books|manga)(?:/[a-z][a-z0-9]{0,20}(?:-[a-z0-9]{1,16}){1,5}){1,4}/?"))
                return false;
            if (root) return true;
            return a.getRawPath().split("/", 3)[1].equals(b.getRawPath().split("/", 3)[1]);
        } catch (IllegalArgumentException ex) { return false; }
    }

    private static boolean safe(java.net.URI uri, String raw, boolean exactRootChapter) {
        if (!"https".equals(uri.getScheme()) || uri.getRawUserInfo() != null || uri.getRawQuery() != null
                || uri.getRawFragment() != null || uri.getPort() != -1 || uri.getHost() == null) return false;
        String host = uri.getHost();
        String path = uri.getRawPath();
        if (!host.matches("[a-z][a-z0-9.-]*\\.[a-z]{2,}") || path == null || !path.startsWith("/")
                || !raw.equals("https://" + host + path)
                || (!path.matches("/(?:[a-z0-9-]+/)*[a-z0-9-]*") && !exactRootChapter)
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
        if (enabled(id, original) && destination(id, original).equals(from)
                && eligiblePoint(original, to) && autoAdvance(from, to))
            prefs.edit().putString(key(id), to).apply();
    }
}
