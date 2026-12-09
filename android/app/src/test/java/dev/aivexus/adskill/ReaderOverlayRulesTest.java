package dev.aivexus.adskill;

import static org.junit.Assert.*;

import android.content.Context;
import android.content.SharedPreferences;

import java.net.URI;

import org.json.JSONArray;
import org.junit.Before;
import org.junit.Test;
import org.junit.runner.RunWith;
import org.robolectric.RobolectricTestRunner;
import org.robolectric.RuntimeEnvironment;
import org.robolectric.annotation.Config;

@RunWith(RobolectricTestRunner.class)
@Config(sdk = 34)
public class ReaderOverlayRulesTest {
    private static final String STORE = "reader_overlay_rules";
    private Context app;
    private SharedPreferences prefs;

    @Before public void resetStorage() {
        app = RuntimeEnvironment.getApplication();
        prefs = app.getSharedPreferences(STORE, Context.MODE_PRIVATE);
        assertTrue(prefs.edit().clear().commit());
    }

    private static URI url(String value) {
        return URI.create(value);
    }

    private static JSONArray rule(String id) {
        return new JSONArray().put("DIV").put("fixed").put("id").put(id);
    }

    @Test public void reopensScopeAndResetsOnlyTheExactSite() {
        URI chapter = url("https://manhuaplus.com/series-a/chapter-1/?token=private#panel");
        URI sibling = url("https://MANHUAPLUS.com:443/series-a/chapter-2/");
        URI otherSeries = url("https://manhuaplus.com/series-b/chapter-1/");
        URI otherOrigin = url("https://www.manhuaplus.com/series-a/chapter-2/");
        URI otherPort = url("https://manhuaplus.com:8443/series-a/chapter-2/");
        JSONArray original = rule("dadanews-ad-tray");
        JSONArray foreign = rule("other-ad-tray");

        ReaderOverlayRules initial = new ReaderOverlayRules(app);
        assertTrue(initial.remember(chapter, original));
        assertTrue(initial.remember(otherOrigin, foreign));
        assertTrue(initial.remember(otherPort, foreign));

        ReaderOverlayRules reopened = new ReaderOverlayRules(app);
        assertEquals(new JSONArray().put(original).toString(), reopened.read(sibling).toString());
        assertEquals(0, reopened.read(otherSeries).length());
        assertEquals(new JSONArray().put(foreign).toString(), reopened.read(otherOrigin).toString());
        assertEquals(new JSONArray().put(foreign).toString(), reopened.read(otherPort).toString());
        for (String key : prefs.getAll().keySet()) {
            assertFalse(key.contains("/series-a/"));
            assertFalse(key.contains("private"));
        }

        reopened.resetSite(sibling);
        assertEquals(0, new ReaderOverlayRules(app).read(chapter).length());
        assertEquals(1, new ReaderOverlayRules(app).read(otherOrigin).length());
        assertEquals(1, new ReaderOverlayRules(app).read(otherPort).length());
    }

    @Test public void limitsRulesAndScopesWithoutEvictingSavedChoices() {
        ReaderOverlayRules storage = new ReaderOverlayRules(app);
        URI first = url("https://manhuaplus.com/series-0/chapter-1/");
        for (int i = 0; i < 24; i++) {
            assertTrue(storage.remember(first, rule("known-ad-box-" + i)));
        }
        assertTrue(storage.remember(first, rule("known-ad-box-0")));
        assertFalse(storage.remember(first, rule("known-ad-box-24")));
        assertEquals(24, storage.read(first).length());

        for (int i = 1; i < 48; i++) {
            URI scope = url("https://manhuaplus.com/series-" + i + "/chapter-1/");
            assertTrue(storage.remember(scope, rule("known-ad-box-0")));
        }
        assertFalse(storage.remember(url("https://manhuaplus.com/series-48/chapter-1/"),
            rule("known-ad-box-0")));
        assertEquals(48, prefs.getAll().size());
        assertEquals(24, new ReaderOverlayRules(app).read(first).length());
    }

    @Test public void refusesUnsafeRulesAndNonCanonicalPaths() {
        ReaderOverlayRules storage = new ReaderOverlayRules(app);
        URI chapter = url("https://manhuaplus.com/series-a/chapter-1/");
        assertFalse(storage.remember(chapter, rule("login-ad-prompt")));
        assertFalse(storage.remember(chapter, rule("ad-overlay")));
        assertFalse(storage.remember(chapter, rule("ad-box'],main,[id='")));
        assertFalse(storage.remember(url("https://manhuaplus.com/series-a/../chapter-2/"),
            rule("known-ad-box-0")));
        assertFalse(storage.remember(url("https://manhuaplus.com/series%2Fa/chapter-1/"),
            rule("known-ad-box-0")));
        assertEquals(0, prefs.getAll().size());
    }
}
