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
import org.robolectric.shadows.ShadowPopupMenu;
import android.view.Menu;

@RunWith(RobolectricTestRunner.class)
@Config(sdk = 34)
public final class ProtectedBrowserTabsTest {
    @Test public void attachmentCallbackOffersSameOriginAndCancelDoesNothing() {
        try (var controller = Robolectric.buildActivity(ProtectedBrowserActivity.class).setup()) {
            var activity = controller.get();
            View root = activity.getWindow().getDecorView();
            var address = find(root, EditText.class, null, false);
            var view = find(root, WebView.class, null, true);
            String loaded = "https://reader.example/index";
            address.setText(loaded);
            find(root, Button.class, "Apri indirizzo", false).performClick();
            view.getWebViewClient().onPageCommitVisible(view, loaded);
            org.robolectric.shadows.ShadowWebView webShadow = org.robolectric.shadow.api.Shadow.extract(view);
            var listener = webShadow.getDownloadListener();
            listener.onDownloadStart("https://reader.example/notes.txt", null, null, "text/plain", 5);
            var dialog = ShadowAlertDialog.getLatestAlertDialog();
            ShadowAlertDialog dialogShadow = org.robolectric.shadow.api.Shadow.extract(dialog);
            assertEquals("Scarica questo file", dialogShadow.getTitle().toString());
            dialog.getButton(android.app.AlertDialog.BUTTON_NEGATIVE).performClick();
            org.robolectric.shadows.ShadowLooper ui = org.robolectric.shadow.api.Shadow.extract(android.os.Looper.getMainLooper());
            ui.idle();
            org.robolectric.shadows.ShadowActivity screen = org.robolectric.shadow.api.Shadow.extract(activity);
            assertNull(screen.getNextStartedActivity());
            listener.onDownloadStart("https://other.example/notes.txt", null, null, "text/plain", 5);
            assertSame(dialog, ShadowAlertDialog.getLatestAlertDialog());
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

    @Test public void commonActionsVisibleAndSameMenuIncludesIntegratedTor() {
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
            assertEquals(5, groups.size());
            assertEquals("Schede", groups.getItem(0).getTitle());
            assertEquals("Pagina e zoom", groups.getItem(1).getTitle());
            Menu pageActions = groups.getItem(1).getSubMenu();
            var findOnPage = pageActions.getItem(pageActions.size() - 1);
            assertEquals("Trova nella pagina", findOnPage.getTitle());
            assertFalse(findOnPage.isEnabled());
            assertEquals("Preferiti e cronologia", groups.getItem(2).getTitle());
            assertEquals("Protezione pagina", groups.getItem(3).getTitle());
            assertEquals("Tor", groups.getItem(4).getTitle());
            Menu tor = groups.getItem(4).getSubMenu();
            assertEquals(3, tor.size());
            assertEquals("Lettore Tor integrato", tor.getItem(0).getTitle());
            assertEquals("Avvia Tor Browser senza indirizzo", tor.getItem(1).getTitle());
            assertEquals("Nuovo indirizzo in Tor Browser", tor.getItem(2).getTitle());
            popup.dismiss();
            protection.performClick();
            assertEquals(4, ShadowPopupMenu.getLatestPopupMenu().getMenu().size());
            ShadowPopupMenu.getLatestPopupMenu().dismiss();
        }
    }

    @Test public void findInPageUsesTheOrdinaryTabAndClearsWhenChangingTabs() {
        try (var controller = Robolectric.buildActivity(ProtectedBrowserActivity.class).setup()) {
            View root = controller.get().getWindow().getDecorView();
            EditText address = find(root, EditText.class, null, false);
            WebView web = find(root, WebView.class, null, true);
            String url = "https://example.test/guide";
            address.setText(url);
            find(root, Button.class, "Apri indirizzo", false).performClick();
            web.getWebViewClient().onPageCommitVisible(web, url);

            tapMenu(root, "Trova nella pagina");
            EditText term = find(root, EditText.class, "Testo da trovare nella pagina", true);
            assertNotNull(term);
            term.setText("parola");
            assertEquals(url, web.getUrl());
            assertEquals(url, address.getText().toString());
            assertNotNull(find(root, Button.class, "Risultato precedente", true));
            assertNotNull(find(root, Button.class, "Risultato successivo", true));

            tapMenu(root, "Nuova scheda");
            assertEquals("", term.getText().toString());
            assertEquals(View.GONE, ((View) term.getParent()).getVisibility());
            assertEquals("", address.getText().toString());
        }
    }

    @Test public void integratedReaderLaunchStaysInsideAppAndDoesNotImportTheOrdinaryTab() {
        try (var controller = Robolectric.buildActivity(ProtectedBrowserActivity.class).setup()) {
            var activity = controller.get();
            View root = activity.getWindow().getDecorView();
            find(root, EditText.class, null, false).setText("https://normal.example/");
            tapMenu(root, "Lettore Tor integrato");
            var launched = TestShadows.shadowOf(activity).getNextStartedActivity();
            assertNotNull(launched);
            assertEquals(TorReaderActivity.class.getName(), launched.getComponent().getClassName());
            assertNull(launched.getData());
            assertNull(launched.getExtras());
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
            var app = TestShadows.shadowOf(activity);

            tapMenu(root, "Nuovo indirizzo in Tor Browser");
            TestShadows.shadowOf(android.os.Looper.getMainLooper()).idle();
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

    @Test public void torStartSendsOnlyAnExplicitLauncherIntentWithoutPageData() {
        try (var controller = Robolectric.buildActivity(ProtectedBrowserActivity.class).setup()) {
            ProtectedBrowserActivity activity = controller.get();
            String pkg = TorHandoff.PACKAGE;
            var query = new android.content.Intent(android.content.Intent.ACTION_MAIN)
                .addCategory(android.content.Intent.CATEGORY_LAUNCHER).setPackage(pkg);
            var appInfo = new android.content.pm.ApplicationInfo();
            appInfo.packageName = pkg;
            var component = new android.content.pm.ActivityInfo();
            component.packageName = pkg;
            component.name = pkg + ".Fixture";
            component.applicationInfo = appInfo;
            component.exported = true;
            component.enabled = true;
            var resolved = new android.content.pm.ResolveInfo();
            resolved.activityInfo = component;
            TestShadows.shadowOf(activity.getPackageManager())
                .addResolveInfoForIntent(query, resolved);
            View root = activity.getWindow().getDecorView();
            EditText address = find(root, EditText.class, null, false);
            address.setText("https://private.example/?session=fixture");
            WebView web = find(root, WebView.class, null, true);
            String startingUrl = web.getUrl();

            tapMenu(root, "Avvia Tor Browser senza indirizzo");
            var launched = TestShadows.shadowOf(activity).getNextStartedActivity();
            assertNotNull(launched);
            assertEquals(android.content.Intent.ACTION_MAIN, launched.getAction());
            assertEquals(pkg, launched.getComponent().getPackageName());
            assertNull(launched.getData());
            assertNull(launched.getExtras());
            assertNull(launched.getClipData());
            assertEquals(startingUrl, web.getUrl());
        }
    }

    @Test public void torStartWhenNotInstalledDoesNotOpenAnyBrowser() {
        try (var controller = Robolectric.buildActivity(ProtectedBrowserActivity.class).setup()) {
            var activity = controller.get();
            tapMenu(activity.getWindow().getDecorView(), "Avvia Tor Browser senza indirizzo");
            assertNull(TestShadows.shadowOf(activity).getNextStartedActivity());
            assertEquals("Tor Browser non disponibile", TestShadows
                .shadowOf(ShadowAlertDialog.getLatestAlertDialog()).getTitle().toString());
        }
    }

    @Test public void torHandoffUsesOnlyConfirmedVisibleHttpsPage() {
        try (var controller = Robolectric.buildActivity(ProtectedBrowserActivity.class).setup()) {
            ProtectedBrowserActivity activity = controller.get();
            View root = activity.getWindow().getDecorView();
            EditText address = find(root, EditText.class, null, false);
            WebView web = find(root, WebView.class, null, true);
            var app = TestShadows.shadowOf(activity);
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
        var application = TestShadows.shadowOf(org.robolectric.RuntimeEnvironment.getApplication());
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
            assertEquals("Tor Browser non disponibile", TestShadows
                .shadowOf(ShadowAlertDialog.getLatestAlertDialog()).getTitle().toString());
            assertNull(TestShadows.shadowOf(activity).getNextStartedActivity());
        } finally {
            application.checkActivities(false);
        }
    }

    private static void tapTorDialog(int button) {
        ShadowAlertDialog.getLatestAlertDialog().getButton(button).performClick();
        // AlertController dispatches its button listener using a main-looper Handler.
        TestShadows.shadowOf(android.os.Looper.getMainLooper()).idle();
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
