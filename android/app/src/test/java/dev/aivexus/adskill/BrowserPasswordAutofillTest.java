package dev.aivexus.adskill;

import static org.junit.Assert.*;
import android.app.AlertDialog;
import android.net.Uri;
import android.os.Looper;
import android.view.View;
import android.view.ViewGroup;
import android.webkit.WebResourceRequest;
import android.webkit.WebView;
import android.widget.Button;
import android.widget.EditText;
import java.util.Collections;
import java.util.Map;
import org.junit.Test;
import org.junit.runner.RunWith;
import org.robolectric.Robolectric;
import org.robolectric.RobolectricTestRunner;
import org.robolectric.Shadows;
import org.robolectric.annotation.Config;
import org.robolectric.shadows.ShadowAlertDialog;
import org.robolectric.shadows.ShadowPopupMenu;

@RunWith(RobolectricTestRunner.class)
@Config(sdk = 34)
public final class BrowserPasswordAutofillTest {
    private static final int NO = View.IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS;
    private static final int YES = View.IMPORTANT_FOR_AUTOFILL_YES;

    @Test public void menuOptInRestrictsAutofillToActiveCommittedProtectedPage() {
        try (var controller = Robolectric.buildActivity(ProtectedBrowserActivity.class).setup()) {
            View root = controller.get().getWindow().getDecorView();
            EditText address = find(root, EditText.class, "Cerca o digita un URL", true);
            WebView web = find(root, WebView.class, null, true);
            assertNotNull(address);
            assertNotNull(web);
            assertFalse(address.isImportantForAutofill());
            assertEquals(NO, web.getImportantForAutofill());

            String page = "https://accounts.example/login";
            address.setText(page);
            find(root, Button.class, "Apri indirizzo", true).performClick();
            assertEquals(NO, web.getImportantForAutofill());
            web.getWebViewClient().onPageCommitVisible(web, page);
            assertEquals(NO, web.getImportantForAutofill());

            menu(root, "Password e compilazione automatica");
            AlertDialog dialog = ShadowAlertDialog.getLatestAlertDialog();
            assertEquals("Attiva", dialog.getButton(AlertDialog.BUTTON_POSITIVE).getText().toString());
            tap(dialog, AlertDialog.BUTTON_POSITIVE);
            assertEquals(YES, web.getImportantForAutofill());
            assertFalse(address.isImportantForAutofill());

            assertTrue(web.getWebViewClient().shouldOverrideUrlLoading(web, externalUrl(true)));
            assertEquals(NO, web.getImportantForAutofill());
            web.getWebViewClient().onPageStarted(web, page, null);
            web.getWebViewClient().onPageCommitVisible(web, page);
            assertEquals(YES, web.getImportantForAutofill());

            assertTrue(web.getWebViewClient().shouldOverrideUrlLoading(web, externalUrl(false)));
            assertEquals(NO, web.getImportantForAutofill());
            web.getWebViewClient().onPageStarted(web, page, null);
            assertEquals(NO, web.getImportantForAutofill());
            web.getWebViewClient().onPageCommitVisible(web, page);
            assertEquals(YES, web.getImportantForAutofill());

            menu(root, "Nuova scheda");
            assertEquals(NO, web.getImportantForAutofill());
            assertEquals(NO, find(root, WebView.class, null, true).getImportantForAutofill());
            menu(root, "Chiudi scheda");
            assertEquals(YES, web.getImportantForAutofill());

            controller.pause();
            assertEquals(NO, web.getImportantForAutofill());
            controller.resume();
            assertEquals(YES, web.getImportantForAutofill());

            menu(root, "Password e compilazione automatica");
            dialog = ShadowAlertDialog.getLatestAlertDialog();
            assertEquals("Disattiva", dialog.getButton(AlertDialog.BUTTON_POSITIVE).getText().toString());
            tap(dialog, AlertDialog.BUTTON_POSITIVE);
            assertEquals(NO, web.getImportantForAutofill());
        }
    }

    private static void menu(View root, String label) {
        find(root, Button.class, "Menu del browser", true).performClick();
        var popup = ShadowPopupMenu.getLatestPopupMenu();
        assertTrue("Missing menu item: " + label,
            ProtectedBrowserTabsTest.invokeMenuAction(popup.getMenu(), label));
        popup.dismiss();
    }

    private static void tap(AlertDialog dialog, int which) {
        dialog.getButton(which).performClick();
        Shadows.shadowOf(Looper.getMainLooper()).idle();
    }

    private static WebResourceRequest externalUrl(boolean redirected) {
        return new WebResourceRequest() {
            @Override public Uri getUrl() { return Uri.parse("https://external.example/login"); }
            @Override public boolean isForMainFrame() { return true; }
            @Override public boolean isRedirect() { return redirected; }
            @Override public boolean hasGesture() { return !redirected; }
            @Override public String getMethod() { return "GET"; }
            @Override public Map<String, String> getRequestHeaders() { return Collections.emptyMap(); }
        };
    }

    private static <T extends View> T find(View node, Class<T> type, String label, boolean visible) {
        if (visible && node.getVisibility() != View.VISIBLE) return null;
        if (type.isInstance(node) && (label == null || label.contentEquals(node.getContentDescription())))
            return type.cast(node);
        if (node instanceof ViewGroup group) {
            for (int i = 0; i < group.getChildCount(); i++) {
                T child = find(group.getChildAt(i), type, label, visible);
                if (child != null) return child;
            }
        }
        return null;
    }
}
