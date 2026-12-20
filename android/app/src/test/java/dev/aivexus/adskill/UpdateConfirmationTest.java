package dev.aivexus.adskill;

import static org.junit.Assert.*;
import android.app.Activity;
import android.content.DialogInterface;
import android.view.View;
import android.view.ViewGroup;
import android.widget.Button;
import org.junit.Before;
import org.junit.Test;
import org.junit.runner.RunWith;
import org.robolectric.Robolectric;
import org.robolectric.RobolectricTestRunner;
import org.robolectric.RuntimeEnvironment;
import org.robolectric.annotation.Config;
import org.robolectric.annotation.Implementation;
import org.robolectric.annotation.Implements;
import org.robolectric.shadows.ShadowAlertDialog;

@RunWith(RobolectricTestRunner.class)
@Config(sdk = 34, shadows = UpdateConfirmationTest.LocalUpdater.class)
public final class UpdateConfirmationTest {
    @Implements(UpdateClient.class)
    public static final class LocalUpdater {
        static UpdateClient.DownloadResult pending;
        static int installerRequests;

        @Implementation protected static void check(Activity activity, UpdateClient.Result result) {
            result.ready(new UpdateClient.Release("0.1.26-beta11", "https://example.test/test.apk", "", 0));
        }

        @Implementation protected static void download(Activity activity, UpdateClient.Release release,
                UpdateClient.DownloadResult callback) {
            pending = callback;
        }

        @Implementation protected static void requestInstall(Activity activity) {
            installerRequests++;
        }
    }

    @Before public void reset() {
        LocalUpdater.pending = null;
        LocalUpdater.installerRequests = 0;
        UiPrefs.preferences(RuntimeEnvironment.getApplication()).edit()
            .putBoolean("auto_check", false).commit();
    }

    private static Button button(View view, String title) {
        if (view instanceof Button b && b.isShown() && title.contentEquals(b.getText())) return b;
        if (view instanceof ViewGroup group) {
            for (int i = 0; i < group.getChildCount(); i++) {
                Button found = button(group.getChildAt(i), title);
                if (found != null) return found;
            }
        }
        return null;
    }

    private static Button button(MainActivity activity, String key) {
        return button(activity.getWindow().getDecorView(), UiPrefs.text(activity, key));
    }

    private static void offer(MainActivity activity) {
        button(activity, "settings").performClick();
        button(activity, "check_updates").performClick();
        assertNull(LocalUpdater.pending);
        assertEquals(0, LocalUpdater.installerRequests);
        assertTrue(ShadowAlertDialog.getLatestAlertDialog().isShowing());
    }

    @Test public void verifiedDownloadHandOffDoesNotShowSecondDialog() {
        try (var controller = Robolectric.buildActivity(MainActivity.class).setup()) {
            MainActivity activity = controller.get();
            offer(activity);
            var offer = ShadowAlertDialog.getLatestAlertDialog();
            offer.getButton(DialogInterface.BUTTON_POSITIVE).performClick();
            org.robolectric.Shadows.shadowOf(android.os.Looper.getMainLooper()).idle();
            controller.windowFocusChanged(true);
            assertNotNull(LocalUpdater.pending);
            assertEquals(0, LocalUpdater.installerRequests);
            LocalUpdater.pending.ready();
            assertEquals(1, LocalUpdater.installerRequests);
            assertSame(offer, ShadowAlertDialog.getLatestAlertDialog());
            assertFalse(offer.isShowing());
        }
    }

    @Test public void failedVerificationCannotOpenInstaller() {
        try (var controller = Robolectric.buildActivity(MainActivity.class).setup()) {
            MainActivity activity = controller.get();
            offer(activity);
            ShadowAlertDialog.getLatestAlertDialog().getButton(DialogInterface.BUTTON_POSITIVE).performClick();
            org.robolectric.Shadows.shadowOf(android.os.Looper.getMainLooper()).idle();
            LocalUpdater.pending.error("invalid digest fixture");
            assertNull(button(activity, "install"));
            assertEquals(0, LocalUpdater.installerRequests);
        }
    }

    @Test public void backgroundDownloadWaitsForExplicitRetry() {
        try (var controller = Robolectric.buildActivity(MainActivity.class).setup()) {
            MainActivity activity = controller.get();
            offer(activity);
            ShadowAlertDialog.getLatestAlertDialog().getButton(DialogInterface.BUTTON_POSITIVE).performClick();
            org.robolectric.Shadows.shadowOf(android.os.Looper.getMainLooper()).idle();
            controller.pause();
            LocalUpdater.pending.ready();
            assertEquals(0, LocalUpdater.installerRequests);
            controller.resume().windowFocusChanged(true);
            assertEquals(0, LocalUpdater.installerRequests);
            button(activity, "install").performClick();
            assertEquals(1, LocalUpdater.installerRequests);
        }
    }
}
