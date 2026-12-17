package dev.aivexus.adskill;

import static org.junit.Assert.*;

import android.content.Context;
import android.view.MenuItem;
import android.view.View;
import android.view.ViewGroup;
import android.view.WindowInsets;
import android.graphics.Insets;
import android.webkit.WebView;
import android.widget.Button;
import android.widget.EditText;
import android.widget.ImageButton;
import org.junit.Test;
import org.junit.runner.RunWith;
import org.robolectric.Robolectric;
import org.robolectric.RobolectricTestRunner;
import org.robolectric.annotation.Config;
import org.robolectric.shadows.ShadowPopupMenu;

@RunWith(RobolectricTestRunner.class)
@Config(sdk = 35)
public final class ProtectedBrowserLayoutTest {
    @Test public void toolbarCanMoveAndPersistWithoutReplacingPageOrLosingTypedText() {
        try (var controller = Robolectric.buildActivity(ProtectedBrowserActivity.class).setup()) {
            View root = controller.get().getWindow().getDecorView();
            EditText address = find(root, EditText.class, "Cerca o digita un URL");
            WebView web = find(root, WebView.class, null);
            ViewGroup toolbar = (ViewGroup) address.getParent();
            ViewGroup viewport = (ViewGroup) web.getParent();
            ViewGroup shell = (ViewGroup) toolbar.getParent();
            assertTrue(shell.indexOfChild(toolbar) < shell.indexOfChild(viewport));
            assertTrue(address.requestFocus());
            address.setText("https://example.test/bozza");

            move(root, "Barra indirizzi in basso");
            assertTrue(shell.indexOfChild(toolbar) > shell.indexOfChild(viewport));
            assertSame(web, find(root, WebView.class, null));
            assertSame(address, find(root, EditText.class, "Cerca o digita un URL"));
            assertEquals("https://example.test/bozza", address.getText().toString());
            assertNotNull(find(root, ImageButton.class, "Indietro"));
            var insetBuilder = new WindowInsets.Builder()
                .setInsets(WindowInsets.Type.systemBars(), Insets.of(0, 24, 0, 36));
            shell.dispatchApplyWindowInsets(insetBuilder.build());
            assertEquals(36, shell.getPaddingBottom());
            shell.dispatchApplyWindowInsets(insetBuilder
                .setInsets(WindowInsets.Type.ime(), Insets.of(0, 0, 0, 210)).build());
            assertEquals(210, shell.getPaddingBottom());
            assertEquals(24, shell.getPaddingTop());
            assertNotNull(find(root, Button.class, "Schede (1/8)"));
        }

        try (var controller = Robolectric.buildActivity(ProtectedBrowserActivity.class).setup()) {
            View root = controller.get().getWindow().getDecorView();
            ViewGroup toolbar = (ViewGroup) find(root, EditText.class, "Cerca o digita un URL").getParent();
            ViewGroup viewport = (ViewGroup) find(root, WebView.class, null).getParent();
            ViewGroup shell = (ViewGroup) toolbar.getParent();
            assertTrue(shell.indexOfChild(toolbar) > shell.indexOfChild(viewport));
            move(root, "Barra indirizzi in alto");
            assertTrue(shell.indexOfChild(toolbar) < shell.indexOfChild(viewport));
            assertFalse(controller.get().getSharedPreferences("private_browser_history",
                Context.MODE_PRIVATE).getBoolean("address_bar_at_bottom", true));
        }
    }

    private static void move(View root, String label) {
        Button menu = find(root, Button.class, "Menu del browser");
        assertNotNull(menu);
        menu.performClick();
        var popup = ShadowPopupMenu.getLatestPopupMenu();
        var groups = popup.getMenu();
        for (int i = 0; i < groups.size(); i++) {
            var group = groups.getItem(i);
            if (!"Pagina e zoom".contentEquals(group.getTitle())) continue;
            var actions = group.getSubMenu();
            for (int j = 0; j < actions.size(); j++) {
                MenuItem action = actions.getItem(j);
                if (label.contentEquals(action.getTitle())) {
                    assertTrue(actions.performIdentifierAction(action.getItemId(), 0));
                    popup.dismiss();
                    return;
                }
            }
        }
        fail("Missing layout action: " + label);
    }

    private static <T extends View> T find(View node, Class<T> type, String description) {
        if (type.isInstance(node) && (description == null
                || description.equals(node.getContentDescription()))) return type.cast(node);
        if (node instanceof ViewGroup group) {
            for (int i = 0; i < group.getChildCount(); i++) {
                T result = find(group.getChildAt(i), type, description);
                if (result != null) return result;
            }
        }
        return null;
    }
}
