package dev.aivexus.adskill;

import static org.junit.Assert.*;
import android.app.AlertDialog;
import android.content.Context;
import android.os.Looper;
import android.view.View;
import android.view.ViewGroup;
import android.webkit.WebView;
import android.widget.Button;
import android.widget.EditText;
import java.util.ArrayList;
import java.util.List;
import org.junit.Test;
import org.junit.runner.RunWith;
import org.robolectric.Robolectric;
import org.robolectric.RobolectricTestRunner;
import org.robolectric.RuntimeEnvironment;
import org.robolectric.annotation.Config;
import org.robolectric.shadows.ShadowAlertDialog;
import org.robolectric.shadows.ShadowPopupMenu;

@RunWith(RobolectricTestRunner.class)
@Config(sdk = 34)
public final class BrowserTabRestoreTest {
    @Test public void normalTabRestoreIsOptInDormantAndExplicitAcrossActivityLifecycles() {
        var preferences = RuntimeEnvironment.getApplication()
            .getSharedPreferences("private_normal_tab_restore", Context.MODE_PRIVATE);
        preferences.edit().clear().commit();
        try (var first = Robolectric.buildActivity(ProtectedBrowserActivity.class).setup()) {
            View frame = first.get().getWindow().getDecorView();
            commit(frame, "https://first.example/news/article");
            assertEquals("", preferences.getString("sites_v1", ""));
            choose(frame, "Ripristino schede normali");
            confirm();
            assertEquals(List.of("https://first.example/"),
                RestoredBrowserTabs.decode(preferences.getString("sites_v1", "")).homes());
            choose(frame, "Nuova scheda");
            commit(frame, "https://sensitive.example/%6cogin");
            choose(frame, "Nuova scheda");
            commit(frame, "https://second.example:8443/news");
            EditText bar = find(frame, EditText.class, "Cerca o digita un URL", true);
            assertNotNull(bar);
            bar.setText("https://unsubmitted.example/");
            String data = preferences.getString("sites_v1", "");
            assertEquals(new RestoredBrowserTabs.Snapshot(
                List.of("https://first.example/", "https://second.example:8443/"), 1),
                RestoredBrowserTabs.decode(data));
            assertFalse(data.contains("article"));
            assertFalse(data.contains("sensitive.example"));
            assertFalse(data.contains("unsubmitted.example"));
        }
        try (var next = Robolectric.buildActivity(ProtectedBrowserActivity.class).setup()) {
            View frame = next.get().getWindow().getDecorView();
            var webViews = new ArrayList<WebView>();
            collectWebViews(frame, webViews);
            assertEquals(2, webViews.size());
            for (WebView web : webViews) assertNull("No dormant tab may load automatically", web.getUrl());
            var selected = find(frame, WebView.class, null, true);
            assertSame(webViews.get(1), selected);
            Button reopen = find(frame, Button.class, "Riapri sito", true);
            assertNotNull(reopen);
            reopen.performClick();
            assertEquals("https://second.example:8443/", selected.getUrl());
            assertNull(webViews.get(0).getUrl());

            choose(frame, "Ripristino schede normali");
            confirm();
            assertFalse(preferences.contains("sites_v1"));
        }
        try (var afterOptOut = Robolectric.buildActivity(ProtectedBrowserActivity.class).setup()) {
            var webViews = new ArrayList<WebView>();
            collectWebViews(afterOptOut.get().getWindow().getDecorView(), webViews);
            assertEquals(1, webViews.size());
            assertNull(webViews.get(0).getUrl());
        }
    }

    @Test public void acceptsOnlyRecognizableCommittedSiteOriginsAndRejectsTamperedSnapshot() {
        assertEquals("https://example.test/",
            RestoredBrowserTabs.fromCommitted("https://EXAMPLE.test:443/path/article"));
        assertNull(RestoredBrowserTabs.fromCommitted("https://example.test/?state=secret"));
        assertNull(RestoredBrowserTabs.fromCommitted("https://example.test/#access_token=secret"));
        assertNull(RestoredBrowserTabs.fromCommitted("https://example.test/private/%6fAuth/callback"));
        assertNull(RestoredBrowserTabs.fromCommitted("https://accounts.example.test/"));
        assertNull(RestoredBrowserTabs.fromCommitted("https://example.onion/"));
        assertNull(RestoredBrowserTabs.fromCommitted("http://example.test/"));
        assertNull(RestoredBrowserTabs.fromCommitted("https://user:pass@example.test/"));
        assertNull(RestoredBrowserTabs.fromStored("https://example.test/secret"));
        assertNull(RestoredBrowserTabs.fromStored("https://example.test/?state=secret"));
        assertTrue(RestoredBrowserTabs.decode("broken").homes().isEmpty());

        String data = "{\"selected\":2,\"homes\":[\"https://first.example/\",\"https://first.example/?secret\",\"https://second.example/\"]}";
        assertEquals(new RestoredBrowserTabs.Snapshot(List.of("https://first.example/", "https://second.example/"), 1),
            RestoredBrowserTabs.decode(data));
    }

    private static void commit(View frame, String url) {
        var bar = find(frame, EditText.class, "Cerca o digita un URL", true);
        assertNotNull(bar);
        bar.setText(url);
        find(frame, Button.class, "Apri indirizzo", true).performClick();
        var web = find(frame, WebView.class, null, true);
        web.getWebViewClient().onPageCommitVisible(web, url);
    }

    private static void choose(View frame, String label) {
        var menu = find(frame, Button.class, "Menu del browser", true);
        assertNotNull(menu);
        menu.performClick();
        var popup = ShadowPopupMenu.getLatestPopupMenu();
        assertNotNull(popup);
        assertTrue(ProtectedBrowserTabsTest.invokeMenuAction(popup.getMenu(), label));
        popup.dismiss();
    }

    private static void confirm() {
        var dialog = ShadowAlertDialog.getLatestAlertDialog();
        assertNotNull(dialog);
        dialog.getButton(AlertDialog.BUTTON_POSITIVE).performClick();
        TestShadows.shadowOf(Looper.getMainLooper()).idle();
    }

    private static void collectWebViews(View node, List<WebView> result) {
        if (node instanceof WebView web) result.add(web);
        if (node instanceof ViewGroup group)
            for (int i = 0; i < group.getChildCount(); i++)
                collectWebViews(group.getChildAt(i), result);
    }

    private static <T extends View> T find(View node, Class<T> type, String label, boolean visible) {
        if (visible && node.getVisibility() != View.VISIBLE) return null;
        if (type.isInstance(node) && (label == null || (node.getContentDescription() != null && label.contentEquals(node.getContentDescription()))
                || (node instanceof Button button && label.contentEquals(button.getText())))) return type.cast(node);
        if (node instanceof ViewGroup group)
            for (int i = 0; i < group.getChildCount(); i++) {
                T child = find(group.getChildAt(i), type, label, visible);
                if (child != null) return child;
            }
        return null;
    }
}
