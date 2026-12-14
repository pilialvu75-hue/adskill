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
            find(root, Button.class, "Apri", false).performClick();
            assertFalse(override(first, "https://first.example/next", true, false));
            assertTrue(override(first, "https://jump.example/", true, false));
            assertNotNull(find(root, Button.class, "Apri jump.example:443", true));

            find(root, Button.class, "Nuova scheda", false).performClick();
            WebView second = find(root, WebView.class, null, true);
            assertNotNull(second);
            assertNotSame(first, second);
            assertNotNull(find(root, Button.class, "Schede (2/8)", true));
            assertNull(find(root, Button.class, "Apri jump.example:443", true));
            assertEquals("", address.getText().toString());
            address.setText("https://second.example/");
            find(root, Button.class, "Apri", false).performClick();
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

            find(root, Button.class, "Chiudi scheda", true).performClick();
            assertSame(second, find(root, WebView.class, null, true));
            assertNotNull(find(root, Button.class, "Schede (1/8)", true));
            find(root, Button.class, "Chiudi scheda", true).performClick();
            assertNotSame(second, find(root, WebView.class, null, true));
            assertEquals("", address.getText().toString());
        } finally {
            controller.pause().stop().destroy();
        }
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
            && (label == null || label.contentEquals(((Button) node).getText()))) return type.cast(node);
        if (node instanceof ViewGroup group) {
            for (int i = 0; i < group.getChildCount(); i++) {
                T found = find(group.getChildAt(i), type, label, visible);
                if (found != null) return found;
            }
        }
        return null;
    }
}
