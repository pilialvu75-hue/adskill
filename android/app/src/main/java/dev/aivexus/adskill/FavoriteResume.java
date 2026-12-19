package dev.aivexus.adskill;

import android.content.Context;
import java.util.regex.Pattern;

/** Only an explicitly supported public reader route. No generalized URL discovery. */
public final class FavoriteResume {
    private static final Pattern CHAPTER = Pattern.compile(
            "https://manhuaplus\\.com/manga/([a-z][a-z0-9]{0,30}(?:-[a-z0-9]{1,30}){1,8})/chapter-([1-9][0-9]{0,4})(?:-([1-9][0-9]{0,2}))?/?");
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
    static boolean sameSeries(String a, String b) {
        var x = parse(a); var y = parse(b);
        return x != null && y != null && x.series.equals(y.series);
    }

    private final android.content.SharedPreferences prefs;
    public FavoriteResume(Context context) {
        prefs = context.getSharedPreferences("selected_favorite_resume_v1", Context.MODE_PRIVATE);
    }
    private static String key(long id) { return "resume_" + id; }
    public boolean enabled(long id, String original) {
        return id > 0 && supported(original) && sameSeries(original, prefs.getString(key(id), null));
    }
    public String destination(long id, String original) {
        return enabled(id, original) ? prefs.getString(key(id), original) : original;
    }
    public void enableOrReset(long id, String original) {
        if (id > 0 && supported(original)) prefs.edit().putString(key(id), original).apply();
    }
    public void disable(long id) { prefs.edit().remove(key(id)).apply(); }
    public void advance(long id, String original, String from, String to) {
        if (enabled(id, original) && destination(id, original).equals(from) && next(from, to))
            prefs.edit().putString(key(id), to).apply();
    }
}
