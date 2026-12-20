package dev.aivexus.adskill;

import static org.junit.Assert.*;
import android.net.Uri;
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
import org.robolectric.annotation.Config;
import org.robolectric.shadows.ShadowAlertDialog;
import org.robolectric.shadows.ShadowDialog;
import org.robolectric.shadows.ShadowPopupMenu;
import android.view.Menu;

@RunWith(RobolectricTestRunner.class)
@Config(sdk = 34)
public final class ProtectedBrowserTabsTest {
    @Test public void clearAddressEditsOnlyFieldAndDoesNotReloadOrClose() {
        try (var controller = Robolectric.buildActivity(ProtectedBrowserActivity.class).setup()) {
            var activity = controller.get();
            var view = activity.getWindow().getDecorView();
            UiPrefs.preferences(activity).edit().putString(UiPrefs.LANG, "fr").commit();
            // The accessibility label is selected on Activity creation, not when this setting changes.
            controller.recreate();
            activity = controller.get();
            view = activity.getWindow().getDecorView();
            try {
                var field = find(view, EditText.class, null, false);
                var web = find(view, WebView.class, null, true);
                assertNull(find(view, Button.class, "Effacer l’adresse", true));
                String loaded = "https://example.test/reader";
                field.setText(loaded);
                find(view, Button.class, "Apri indirizzo", true).performClick();
                assertEquals(loaded, web.getUrl());
                find(view, Button.class, "Effacer l’adresse", true).performClick();
                assertTrue(field.hasFocus());
                assertEquals("", field.getText().toString());
                assertSame(web, find(view, WebView.class, null, true));
                assertEquals(loaded, web.getUrl());
                field.setText("nuova ricerca");
                web.getWebViewClient().onPageStarted(web, loaded, null);
                assertEquals("nuova ricerca", field.getText().toString());
                assertNotNull(find(view, Button.class, "Effacer l’adresse", true));
            } finally {
                UiPrefs.preferences(activity).edit().remove(UiPrefs.LANG).commit();
            }
        }
    }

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
            var grid = ShadowDialog.getLatestDialog().getWindow().getDecorView();
            assertNotNull(find(grid, Button.class, "Aggiungi una scheda", true));
            var firstCard = find(grid, View.class, "Apri scheda 1: first.example", true);
            assertNotNull(firstCard);
            assertFalse(firstCard.isSelected());
            var secondCard = findByDescriptionPrefix(grid, "Apri scheda 2:");
            assertNotNull(secondCard);
            assertTrue(secondCard.isSelected());
            assertTrue(firstCard.performClick());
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

    @Test public void commonActionsVisibleAndOverflowRetainsFourGroupsSettingsAndQuickUpdate() {
        try (var controller = Robolectric.buildActivity(ProtectedBrowserActivity.class).setup()) {
            View root = controller.get().getWindow().getDecorView();
            var back = find(root, android.widget.ImageButton.class, "Indietro", true);
            var forward = find(root, android.widget.ImageButton.class, "Avanti", true);
            var reload = find(root, android.widget.ImageButton.class, "Ricarica", true);
            var bookmarks = find(root, android.widget.ImageButton.class, "Link salvati", true);
            var protection = find(root, android.widget.ImageButton.class, "Protezione pagina", true);
            assertNotNull(back);
            assertNotNull(forward);
            assertNotNull(reload);
            assertNotNull(bookmarks);
            assertNotNull(protection);
            assertFalse(back.isEnabled());
            assertFalse(forward.isEnabled());
            assertFalse(reload.isEnabled());
            assertTrue(bookmarks.isEnabled());
            assertTrue(protection.isEnabled());
            find(root, Button.class, "Menu del browser", true).performClick();
            var popup = ShadowPopupMenu.getLatestPopupMenu();
            assertNotNull(popup);
            Menu groups = popup.getMenu();
            assertEquals(6, groups.size());
            assertEquals(BrowserStart.settingsLabel(controller.get()), groups.getItem(4).getTitle());
            assertEquals(BrowserStart.updateLabel(controller.get()), groups.getItem(5).getTitle());
            assertEquals("Schede", groups.getItem(0).getTitle());
            assertEquals("Pagina e zoom", groups.getItem(1).getTitle());
            assertEquals("Preferiti e cronologia", groups.getItem(2).getTitle());
            assertEquals("Protezione pagina", groups.getItem(3).getTitle());
            popup.dismiss();
            tapMenu(root, BrowserStart.updateLabel(controller.get()));
            var update = org.robolectric.Shadows.shadowOf(controller.get()).getNextStartedActivity();
            assertNotNull(update);
            assertEquals(QuickUpdateActivity.class.getName(), update.getComponent().getClassName());
            assertNull(update.getData());
            assertNull(update.getExtras());
            protection.performClick();
            assertEquals(4, ShadowPopupMenu.getLatestPopupMenu().getMenu().size());
            ShadowPopupMenu.getLatestPopupMenu().dismiss();
        }
    }

    @Test public void freshTorAddressDoesNotVisitWebViewOrDispatchWithoutConfirmation() {
        try (var controller = Robolectric.buildActivity(ProtectedBrowserActivity.class).setup()) {
            ProtectedBrowserActivity activity = controller.get();
            View root = activity.getWindow().getDecorView();
            EditText address = find(root, EditText.class, null, false);
            WebView web = find(root, WebView.class, null, true);
            String startingPage = web.getUrl();
            String startingAddress = address.getText().toString();
            var app = org.robolectric.Shadows.shadowOf(activity);

            tapMenu(root, "Nuovo indirizzo in Tor Browser");
            org.robolectric.Shadows.shadowOf(android.os.Looper.getMainLooper()).idle();
            var entry = ShadowAlertDialog.getLatestAlertDialog();
            EditText input = find(entry.getWindow().getDecorView(), EditText.class,
                "Indirizzo HTTPS per Tor Browser", false);
            assertNotNull(input);
            input.setText("test non valido");
            tapTorDialog(android.app.AlertDialog.BUTTON_POSITIVE);
            assertNotNull(input.getError());
            assertNull(app.getNextStartedActivity());

            input.setText("https://first.example/a%2Fb?secret=token#fragment");
            tapTorDialog(android.app.AlertDialog.BUTTON_POSITIVE);
            assertNull(app.getNextStartedActivity());
            assertEquals(startingPage, web.getUrl());
            assertEquals(startingAddress, address.getText().toString());
            tapTorDialog(android.app.AlertDialog.BUTTON_POSITIVE);

            var outbound = app.getNextStartedActivity();
            assertNotNull(outbound);
            assertEquals("org.torproject.torbrowser", outbound.getPackage());
            assertEquals("https://first.example/a%2Fb", outbound.getDataString());
            assertNull(outbound.getExtras());
            assertNull(app.getNextStartedActivity());
            assertEquals(startingPage, web.getUrl());
            assertEquals(startingAddress, address.getText().toString());
        }
    }

    @Test public void torHandoffUsesOnlyConfirmedVisibleHttpsPage() {
        try (var controller = Robolectric.buildActivity(ProtectedBrowserActivity.class).setup()) {
            ProtectedBrowserActivity activity = controller.get();
            View root = activity.getWindow().getDecorView();
            EditText address = find(root, EditText.class, null, false);
            WebView web = find(root, WebView.class, null, true);
            var app = org.robolectric.Shadows.shadowOf(activity);
            String loaded = "https://example.test/a%2Fb?secret=token#fragment";
            address.setText(loaded);
            find(root, Button.class, "Apri indirizzo", false).performClick();
            assertFalse(torMenuItem(root).isEnabled());
            web.getWebViewClient().onPageCommitVisible(web, loaded);
            address.setText("https://unsent.example/");
            assertFalse(torMenuItem(root).isEnabled());
            address.setText(loaded);
            assertTrue(override(web, "https://blocked.example/", true, false));
            assertFalse(torMenuItem(root).isEnabled());
            web.getWebViewClient().onPageStarted(web, loaded, null);
            web.getWebViewClient().onPageCommitVisible(web, loaded);

            tapMenu(root, "Apri in Tor Browser");
            assertNull(app.getNextStartedActivity());
            tapTorDialog(android.app.AlertDialog.BUTTON_NEGATIVE);
            assertNull(app.getNextStartedActivity());

            tapMenu(root, "Apri in Tor Browser");
            address.setText("https://unsent.example/");
            tapTorDialog(android.app.AlertDialog.BUTTON_POSITIVE);
            assertNull(app.getNextStartedActivity());

            address.setText(loaded);
            tapMenu(root, "Apri in Tor Browser");
            tapTorDialog(android.app.AlertDialog.BUTTON_POSITIVE);
            var intent = app.getNextStartedActivity();
            assertNotNull(intent);
            assertEquals(android.content.Intent.ACTION_VIEW, intent.getAction());
            assertEquals("org.torproject.torbrowser", intent.getPackage());
            assertEquals("https://example.test/a%2Fb", intent.getDataString());
            assertNull(intent.getExtras());
            assertNull(app.getNextStartedActivity());
        }
    }

    @Test public void torHandoffWithNoInstalledTorNeverFallsBack() {
        var application = org.robolectric.Shadows.shadowOf(org.robolectric.RuntimeEnvironment.getApplication());
        application.checkActivities(true);
        try (var controller = Robolectric.buildActivity(ProtectedBrowserActivity.class).setup()) {
            ProtectedBrowserActivity activity = controller.get();
            View root = activity.getWindow().getDecorView();
            String loaded = "https://example.test/reader?secret=token";
            find(root, EditText.class, null, false).setText(loaded);
            find(root, Button.class, "Apri indirizzo", false).performClick();
            WebView web = find(root, WebView.class, null, true);
            web.getWebViewClient().onPageCommitVisible(web, loaded);
            tapMenu(root, "Apri in Tor Browser");
            tapTorDialog(android.app.AlertDialog.BUTTON_POSITIVE);
            assertEquals("Tor Browser non disponibile", org.robolectric.Shadows
                .shadowOf(ShadowAlertDialog.getLatestAlertDialog()).getTitle().toString());
            assertNull(org.robolectric.Shadows.shadowOf(activity).getNextStartedActivity());
        } finally {
            application.checkActivities(false);
        }
    }

    private static void tapTorDialog(int button) {
        ShadowAlertDialog.getLatestAlertDialog().getButton(button).performClick();
        // AlertController dispatches its button listener using a main-looper Handler.
        org.robolectric.Shadows.shadowOf(android.os.Looper.getMainLooper()).idle();
    }

    private static android.view.MenuItem torMenuItem(View root) {
        find(root, Button.class, "Menu del browser", true).performClick();
        var popup = ShadowPopupMenu.getLatestPopupMenu();
        var item = popup.getMenu().getItem(1).getSubMenu().getItem(2);
        popup.dismiss();
        assertEquals("Apri in Tor Browser", item.getTitle());
        return item;
    }

    private static void tapMenu(View root, String label) {
        Button menu = find(root, Button.class, "Menu del browser", true);
        assertNotNull(menu);
        menu.performClick();
        var popup = ShadowPopupMenu.getLatestPopupMenu();
        assertNotNull(popup);
        assertTrue("Missing browser menu action: " + label, invokeMenuAction(popup.getMenu(), label));
        popup.dismiss();
    }

    static boolean invokeMenuAction(Menu menu, String label) {
        for (int i = 0; i < menu.size(); i++) {
            var item = menu.getItem(i);
            if (item.hasSubMenu()) {
                if (invokeMenuAction(item.getSubMenu(), label)) return true;
            } else if (label.contentEquals(item.getTitle())) {
                assertTrue("Disabled action: " + label, item.isEnabled());
                return menu.performIdentifierAction(item.getItemId(), 0);
            }
        }
        return false;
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

    private static View findByDescriptionPrefix(View node, String prefix) {
        if (node.getVisibility() != View.VISIBLE) return null;
        if (node.getContentDescription() != null && node.getContentDescription().toString().startsWith(prefix)) return node;
        if (node instanceof ViewGroup group)
            for (int i = 0; i < group.getChildCount(); i++) {
                View found = findByDescriptionPrefix(group.getChildAt(i), prefix);
                if (found != null) return found;
            }
        return null;
    }

    private static <T extends View> T find(View node, Class<T> type, String label, boolean visible) {
        if (visible && node.getVisibility() != View.VISIBLE) return null;
        if (type.isInstance(node)
            && (label == null || (node instanceof Button btn && label.contentEquals(btn.getText()))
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
