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
            String clarity = "https://www.clarity.ms/collect";
            assertTrue(blockedResource(web, clarity, "POST", false));
            assertFalse(blockedResource(web, clarity, "GET", false));
            // The navigation guard still rejects an unapproved main-frame origin.
            assertTrue(blockedResource(web, clarity, "POST", true));
            assertFalse(new BrowserTrackerShield("reader.example:443", true)
                    .intercept(BrowserGuard.https(clarity), true, "POST"));
            assertFalse(blockedResource(web, "https://www.clarity.ms/tag/test", "POST", false));
            assertFalse(blockedResource(web, "https://www.clarity.ms:444/collect", "POST", false));
            assertFalse(blockedResource(web, "https://www.clarity.ms.example/collect", "POST", false));
            openShield(root);
            ShadowAlertDialog.getLatestAlertDialog().getButton(android.app.AlertDialog.BUTTON_POSITIVE).performClick();
            org.robolectric.Shadows.shadowOf(android.os.Looper.getMainLooper()).idle();
            assertFalse(blockedResource(web, tracker));
            assertFalse(blockedResource(web, clarity, "POST", false));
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

    @Test public void browserMenuCopiesYouTubeWithoutShareMarkerButDoesNotNavigate() {
        try (var controller = Robolectric.buildActivity(ProtectedBrowserActivity.class).setup()) {
            View root = controller.get().getWindow().getDecorView();
            EditText address = find(root, EditText.class, null, false);
            var go = find(root, Button.class, "Apri indirizzo", true);
            WebView web = find(root, WebView.class, null, true);
            String video = "https://www.youtube.com/watch?v=dQw4w9WgXcQ";
            String raw = video + "&si=session&t=43s&list=example";
            address.setText(raw);
            go.performClick();
            assertEquals(raw, web.getUrl());
            web.getWebViewClient().onPageCommitVisible(web, raw);
            var menuButton = find(root, Button.class, "Menu del browser", true);
            assertNotNull(menuButton);
            menuButton.performClick();
            var menu = ShadowPopupMenu.getLatestPopupMenu();
            assertNotNull(menu);
            assertTrue(ProtectedBrowserTabsTest.invokeMenuAction(menu.getMenu(), "Copia link senza tracciamento"));
            var clipboard = controller.get().getSystemService(android.content.ClipboardManager.class);
            assertEquals(video + "&t=43s&list=example", clipboard.getPrimaryClip().getItemAt(0).getText().toString());
            assertEquals(raw, web.getUrl());
        }
    }

    private static boolean blockedResource(WebView web, String url) {
        return blockedResource(web, url, "GET", false);
    }

    private static boolean blockedResource(WebView web, String url, String method, boolean mainFrame) {
        return web.getWebViewClient().shouldInterceptRequest(web, new WebResourceRequest() {
            @Override public Uri getUrl() { return Uri.parse(url); }
            @Override public boolean isForMainFrame() { return mainFrame; }
            @Override public boolean isRedirect() { return false; }
            @Override public boolean hasGesture() { return false; }
            @Override public String getMethod() { return method; }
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
