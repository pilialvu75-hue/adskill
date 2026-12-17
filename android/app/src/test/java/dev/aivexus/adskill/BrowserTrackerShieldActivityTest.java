package dev.aivexus.adskill;

import static org.junit.Assert.*;
import android.net.Uri;
import android.view.View;
import android.view.ViewGroup;
import android.webkit.WebResourceRequest;
import android.webkit.WebView;
import android.widget.Button;
import android.widget.EditText;
import android.widget.ImageButton;
import java.util.Collections;
import java.util.Map;
import org.junit.Test;
import org.junit.runner.RunWith;
import org.robolectric.Robolectric;
import org.robolectric.RobolectricTestRunner;
import org.robolectric.annotation.Config;
import org.robolectric.shadows.ShadowAlertDialog;
import org.robolectric.shadows.ShadowPopupMenu;

@RunWith(RobolectricTestRunner.class)
@Config(sdk = 34)
public final class BrowserTrackerShieldActivityTest {
    @Test public void trackerExceptionIsScopedAndDoesNotDisableExistingAdsFilter() {
        try (var controller = Robolectric.buildActivity(ProtectedBrowserActivity.class).setup()) {
            View root = controller.get().getWindow().getDecorView();
            EditText address = find(root, EditText.class, null, false);
            var go = find(root, Button.class, "Apri indirizzo", true);
            WebView web = find(root, WebView.class, null, true);
            address.setText("https://reader.example/");
            go.performClick();
            String tracker = "https://www.google-analytics.com/g/collect";
            String knownAd = "https://doubleclick.net/banner";
            assertTrue(blockedResource(web, tracker));
            openShield(root);
            ShadowAlertDialog.getLatestAlertDialog().getButton(android.app.AlertDialog.BUTTON_POSITIVE).performClick();
            org.robolectric.Shadows.shadowOf(android.os.Looper.getMainLooper()).idle();
            assertFalse(blockedResource(web, tracker));
            assertTrue(blockedResource(web, knownAd));

            address.setText("https://second.example/");
            go.performClick();
            assertTrue(blockedResource(web, tracker));
            address.setText("https://reader.example/next");
            go.performClick();
            assertFalse(blockedResource(web, tracker));
            openShield(root);
            ShadowAlertDialog.getLatestAlertDialog().getButton(android.app.AlertDialog.BUTTON_POSITIVE).performClick();
            org.robolectric.Shadows.shadowOf(android.os.Looper.getMainLooper()).idle();
            assertTrue(blockedResource(web, tracker));
        }
    }

    private static boolean blockedResource(WebView web, String url) {
        return web.getWebViewClient().shouldInterceptRequest(web, new WebResourceRequest() {
            @Override public Uri getUrl() { return Uri.parse(url); }
            @Override public boolean isForMainFrame() { return false; }
            @Override public boolean isRedirect() { return false; }
            @Override public boolean hasGesture() { return false; }
            @Override public String getMethod() { return "GET"; }
            @Override public Map<String, String> getRequestHeaders() { return Collections.emptyMap(); }
        }) != null;
    }

    private static void openShield(View root) {
        var control = find(root, ImageButton.class, "Protezione pagina", true);
        assertNotNull(control);
        control.performClick();
        var menu = ShadowPopupMenu.getLatestPopupMenu();
        assertNotNull(menu);
        assertTrue(ProtectedBrowserTabsTest.invokeMenuAction(menu.getMenu(), "Protezione anti-tracciamento"));
        menu.dismiss();
    }

    private static <T extends View> T find(View node, Class<T> type, String label, boolean visible) {
        if (visible && node.getVisibility() != View.VISIBLE) return null;
        if (type.isInstance(node)
                && (label == null || (node.getContentDescription() != null
                && label.contentEquals(node.getContentDescription())))) return type.cast(node);
        if (node instanceof ViewGroup group) {
            for (int i = 0; i < group.getChildCount(); i++) {
                T child = find(group.getChildAt(i), type, label, visible);
                if (child != null) return child;
            }
        }
        return null;
    }
}
