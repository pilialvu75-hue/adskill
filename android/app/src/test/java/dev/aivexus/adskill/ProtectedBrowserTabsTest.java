package dev.aivexus.adskill;

import static org.junit.Assert.*;
import android.net.Uri;
import android.view.View;
import android.view.ViewGroup;
import android.webkit.WebResourceRequest;
import android.webkit.WebView;
import android.widget.Button;
import android.widget.EditText;
import android.widget.ListView;
import java.util.Collections;
import java.util.Map;
import org.junit.Test;
import org.junit.runner.RunWith;
import org.robolectric.Robolectric;
import org.robolectric.RobolectricTestRunner;
import org.robolectric.annotation.Config;
import org.robolectric.shadows.ShadowAlertDialog;

@RunWith(RobolectricTestRunner.class)
@Config(sdk = 34)
public final class ProtectedBrowserTabsTest {
    @Test public void foregroundCannotInheritOtherTabApprovalOrPopups() {
        var controller = Robolectric.buildActivity(ProtectedBrowserActivity.class).setup();
        try {
            ProtectedBrowserActivity activity = controller.get();
            View root = activity.getWindow().getDecorView();
            EditText address = find(root, EditText.class, null, false);
            WebView first = find(root, WebView.class, null, true);
            assertNotNull(first);
            address.setText("https://first.example/");
            find(root, Button.class, "Apri indirizzo", false).performClick();
            assertFalse(override(first, "https://first.example/next", true, false));
            assertTrue(override(first, "https://jump.example/", true, false));
            assertNotNull(find(root, Button.class, "Apri jump.example:443", true));

            assertNull(find(root, Button.class, "Nuova scheda", true));
            tapMenu(root, "Nuova scheda");
            WebView second = find(root, WebView.class, null, true);
            assertNotNull(second);
            assertNotSame(first, second);
            assertNotNull(find(root, Button.class, "Schede (2/8)", true));
            assertNull(find(root, Button.class, "Apri jump.example:443", true));
            assertEquals("", address.getText().toString());
            address.setText("https://second.example/");
            find(root, Button.class, "Apri indirizzo", false).performClick();
            assertTrue(override(second, "https://first.example/", true, true));
            assertNull(find(root, Button.class, "Apri first.example:443", true));
            assertFalse(override(second, "https://second.example/next", true, false));

            assertTrue(override(first, "https://ignored.example/", true, false));
            assertNull(find(root, Button.class, "Apri ignored.example:443", true));
            assertFalse(first.getWebChromeClient().onCreateWindow(first, false, true, null));
            assertFalse(second.getWebChromeClient().onCreateWindow(second, false, true, null));
            assertNotNull(find(root, Button.class, "Schede (2/8)", true));

            find(root, Button.class, "Schede (2/8)", true).performClick();
            ListView choice = ShadowAlertDialog.getLatestAlertDialog().getListView();
            choice.performItemClick(null, 0, choice.getAdapter().getItemId(0));
            assertSame(first, find(root, WebView.class, null, true));
            assertNull(find(root, Button.class, "Apri ignored.example:443", true));
            assertNull(find(root, Button.class, "Apri jump.example:443", true));
            assertFalse(override(first, "https://first.example/next", true, false));
            assertTrue(override(first, "https://second.example/", false, false));

            tapMenu(root, "Chiudi scheda");
            assertSame(second, find(root, WebView.class, null, true));
            assertNotNull(find(root, Button.class, "Schede (1/8)", true));
            tapMenu(root, "Chiudi scheda");
            assertNotSame(second, find(root, WebView.class, null, true));
            assertEquals("", address.getText().toString());
        } finally {
            controller.pause().stop().destroy();
        }
    }

    @Test public void ManhuaPlusPreferenceSurvivesActivityRestart() {
        try (var first = Robolectric.buildActivity(ProtectedBrowserActivity.class).setup()) {
            View root = first.get().getWindow().getDecorView();
            tapMenu(root, "Disattiva filtro ManhuaPlus");
        }
        try (var second = Robolectric.buildActivity(ProtectedBrowserActivity.class).setup()) {
            View root = second.get().getWindow().getDecorView();
            tapMenu(root, "Attiva filtro ManhuaPlus");
        }
    }

    private static void tapMenu(View root, String label) {
        Button menu = find(root, Button.class, "Menu del browser", true);
        assertNotNull(menu);
        menu.performClick();
        ListView list = ShadowAlertDialog.getLatestAlertDialog().getListView();
        for (int i = 0; i < list.getAdapter().getCount(); i++) {
            if (label.equals(list.getAdapter().getItem(i))) {
                assertTrue(list.getAdapter().isEnabled(i));
                list.performItemClick(null, i, list.getAdapter().getItemId(i));
                return;
            }
        }
        fail("Missing browser menu action: " + label);
    }

    private static boolean override(WebView view, String url, boolean gesture, boolean redirect) {
        return view.getWebViewClient().shouldOverrideUrlLoading(view, new WebResourceRequest() {
            @Override public Uri getUrl() { return Uri.parse(url); }
            @Override public boolean isForMainFrame() { return true; }
            @Override public boolean isRedirect() { return redirect; }
            @Override public boolean hasGesture() { return gesture; }
            @Override public String getMethod() { return "GET"; }
            @Override public Map<String, String> getRequestHeaders() { return Collections.emptyMap(); }
        });
    }

    private static <T extends View> T find(View node, Class<T> type, String label, boolean visible) {
        if (visible && node.getVisibility() != View.VISIBLE) return null;
        if (type.isInstance(node)
            && (label == null || label.contentEquals(((Button) node).getText())
                || (node.getContentDescription() != null && label.contentEquals(node.getContentDescription())))) return type.cast(node);
        if (node instanceof ViewGroup group) {
            for (int i = 0; i < group.getChildCount(); i++) {
                T found = find(group.getChildAt(i), type, label, visible);
                if (found != null) return found;
            }
        }
        return null;
    }
}
