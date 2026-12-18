package dev.aivexus.adskill;

import static org.junit.Assert.*;
import android.content.Intent;
import android.net.Uri;
import org.junit.Test;
import org.junit.runner.RunWith;
import org.robolectric.Robolectric;
import org.robolectric.RobolectricTestRunner;
import org.robolectric.annotation.Config;
import static org.robolectric.Shadows.shadowOf;

@RunWith(RobolectricTestRunner.class)
@Config(sdk = 34)
public final class BrowserStartTest {
    @Test public void actualLauncherOpensClassicWhenEverydayUnavailable() {
        var launcher = new Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LAUNCHER);
        var activity = Robolectric.buildActivity(MainActivity.class, launcher).create().get();
        var next = shadowOf(activity).getNextStartedActivity();
        assertNotNull(next);
        assertEquals(ProtectedBrowserActivity.class.getName(), next.getComponent().getClassName());
        assertTrue(activity.isFinishing());
    }

    @Test public void settingsAndExternalIntentsAreNotLauncherIntents() {
        var browser = Robolectric.buildActivity(android.app.Activity.class).create().get();
        BrowserStart.settings(browser);
        var next = shadowOf(browser).getNextStartedActivity();
        assertEquals(MainActivity.class.getName(), next.getComponent().getClassName());
        assertFalse(BrowserStart.isLauncher(next));
        assertFalse(BrowserStart.isLauncher(new Intent(Intent.ACTION_VIEW, Uri.parse("https://example.test/"))));
    }
}
