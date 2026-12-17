package dev.aivexus.adskill;

import static org.junit.Assert.*;
import android.content.ClipData;
import android.content.ClipDescription;
import android.content.ClipboardManager;
import android.view.MenuItem;
import android.view.View;
import android.view.ViewGroup;
import android.webkit.WebView;
import android.widget.Button;
import android.widget.EditText;
import org.junit.Test;
import org.junit.runner.RunWith;
import org.robolectric.Robolectric;
import org.robolectric.RobolectricTestRunner;
import org.robolectric.annotation.Config;
import org.robolectric.shadows.ShadowPopupMenu;

@RunWith(RobolectricTestRunner.class)
@Config(sdk = 34)
public final class ProtectedBrowserCleanCopyTest {
    private static final String TITLE = "Copia link senza tracciamento";

    @Test public void menuCopiesOnlyTheLastCommittedVisiblePageAndDoesNotNavigate() {
        try (var controller = Robolectric.buildActivity(ProtectedBrowserActivity.class).setup()) {
            var activity = controller.get();
            View root = activity.getWindow().getDecorView();
            var clipboard = activity.getSystemService(ClipboardManager.class);
            clipboard.setPrimaryClip(ClipData.newPlainText("sentinel", "unchanged"));
            EditText address = find(root, EditText.class, null);
            WebView web = find(root, WebView.class, null);
            String loaded = "https://example.test/a%2Fb?utm_source=news&id=42#chapter";

            address.setText(loaded);
            find(root, Button.class, "Apri indirizzo").performClick();
            assertFalse(showCopyItem(root).isEnabled());
            ShadowPopupMenu.getLatestPopupMenu().dismiss();
            assertEquals("unchanged", clipboard.getPrimaryClip().getItemAt(0).getText().toString());

            web.getWebViewClient().onPageCommitVisible(web, loaded);
            MenuItem copy = showCopyItem(root);
            assertTrue(copy.isEnabled());
            address.setText("https://typed-but-not-loaded.test/");
            tapCopy(copy);
            assertEquals("unchanged", clipboard.getPrimaryClip().getItemAt(0).getText().toString());

            address.setText(loaded);
            copy = showCopyItem(root);
            assertTrue(copy.isEnabled());
            tapCopy(copy);
            ClipData result = clipboard.getPrimaryClip();
            assertEquals("https://example.test/a%2Fb?id=42#chapter", result.getItemAt(0).getText().toString());
            assertTrue(result.getDescription().getExtras().getBoolean(ClipDescription.EXTRA_IS_SENSITIVE));
            assertEquals(loaded, web.getUrl());
            assertEquals(loaded, address.getText().toString());
        }
    }

    private static void tapCopy(MenuItem item) {
        var popup = ShadowPopupMenu.getLatestPopupMenu();
        var page = popup.getMenu().getItem(1).getSubMenu();
        assertTrue(page.performIdentifierAction(item.getItemId(), 0));
        popup.dismiss();
    }

    private static MenuItem showCopyItem(View root) {
        find(root, Button.class, "Menu del browser").performClick();
        var page = ShadowPopupMenu.getLatestPopupMenu().getMenu().getItem(1).getSubMenu();
        for (int i = 0; i < page.size(); i++) {
            var item = page.getItem(i);
            if (TITLE.contentEquals(item.getTitle())) return item;
        }
        throw new AssertionError("Missing browser action " + TITLE);
    }

    private static <T extends View> T find(View node, Class<T> type, String label) {
        if (type.isInstance(node)
            && (label == null || (node instanceof Button btn && label.contentEquals(btn.getText()))
                || (node.getContentDescription() != null && label.contentEquals(node.getContentDescription())))) return type.cast(node);
        if (node instanceof ViewGroup group) {
            for (int i = 0; i < group.getChildCount(); i++) {
                T match = find(group.getChildAt(i), type, label);
                if (match != null) return match;
            }
        }
        return null;
    }
}
