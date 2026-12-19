package dev.aivexus.adskill;

import static org.junit.Assert.*;
import org.junit.Test;
import org.junit.runner.RunWith;
import org.robolectric.RobolectricTestRunner;
import org.robolectric.RuntimeEnvironment;
import org.robolectric.annotation.Config;

@RunWith(RobolectricTestRunner.class)
@Config(sdk = 35)
public class FavoriteResumeTest {
    private static final String BASE = "https://manhuaplus.com/manga/tales-of-demons-and-gods01/";
    private static final String FIRST = BASE + "chapter-530-1/";
    private static final String SECOND = BASE + "chapter-530-2/";

    @Test public void resumeIsExplicitIndependentAndResetDoesNotChangeOriginal() {
        var ctx = RuntimeEnvironment.getApplication();
        var store = new FavoriteResume(ctx);
        assertFalse(store.enabled(41, FIRST));
        store.advance(41, FIRST, FIRST, SECOND);
        assertEquals(FIRST, store.destination(41, FIRST));
        store.enableOrReset(41, FIRST);
        assertTrue(store.enabled(41, FIRST));
        assertFalse(store.enabled(42, FIRST));
        store.advance(41, FIRST, FIRST, SECOND);
        assertEquals(SECOND, new FavoriteResume(ctx).destination(41, FIRST));
        assertEquals(FIRST, store.destination(42, FIRST));
        store.advance(41, FIRST, FIRST, BASE + "chapter-531/");
        assertEquals(SECOND, store.destination(41, FIRST));
        store.enableOrReset(41, FIRST);
        assertEquals(FIRST, store.destination(41, FIRST));
        store.disable(41);
        assertFalse(new FavoriteResume(ctx).enabled(41, FIRST));
    }

    @Test public void onlyExactReaderAndImmediateForwardStepQualify() {
        assertTrue(FavoriteResume.next(FIRST, SECOND));
        assertTrue(FavoriteResume.next(SECOND, BASE + "chapter-531/"));
        for (String invalid : new String[]{SECOND + "?auth=synthetic", SECOND + "#private",
                "http://manhuaplus.com/manga/tales-of-demons-and-gods01/chapter-530-2/",
                SECOND.replace("manhuaplus.com", "manhuaplus.com.example.org"),
                SECOND.replace("tales-of-demons-and-gods01", "other-reading-series"),
                BASE + "chapter-531-9/", BASE + "chapter-532/", FIRST,
                BASE + "invite/opaque", BASE + "cdn-cgi/access/"} )
            assertFalse(invalid, FavoriteResume.next(FIRST, invalid));
    }
}
