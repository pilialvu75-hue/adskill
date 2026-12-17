package dev.aivexus.adskill;

import static org.junit.Assert.*;
import android.app.AlertDialog;
import android.content.Intent;
import android.content.IntentFilter;
import android.content.pm.ActivityInfo;
import android.content.pm.ResolveInfo;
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
import org.robolectric.annotation.Config;
import org.robolectric.shadows.ShadowAlertDialog;

@RunWith(RobolectricTestRunner.class)
@Config(sdk = 34)
public final class ProtectedBrowserSignInTest {
    private static final String PAGE = "https://aivexus.pages.dev/test?private=value#fragment";
    private static final String LOGIN = "https://aivexus-pages.cloudflareaccess.com/cdn-cgi/access/login/"
        + "aivexus.pages.dev?session=not-forwarded";
    private static final String OPEN = "Continua in ADS Kill";

    @Test public void accessStaysBlockedAndOnlyConfirmedOriginalPageReachesDefaultBrowser() {
        try (var controller = Robolectric.buildActivity(ProtectedBrowserActivity.class).setup()) {
            var activity = controller.get();
            installProbeResolver(activity, false);
            var app = TestShadows.shadowOf(activity);
            View root = activity.getWindow().getDecorView();
            submit(root, PAGE);
            WebView web = find(root, WebView.class, null);
            // Neither a non-navigation request nor a different Access endpoint offers external sign-in.
            assertFalse(override(web, LOGIN, false, true));
            assertNull(find(root, Button.class, OPEN));
            assertTrue(override(web, LOGIN.replace("/login/", "/logout/"), true, false));
            assertNull(find(root, Button.class, OPEN));
            assertTrue(override(web, LOGIN, true, true));
            Button signIn = find(root, Button.class, OPEN);
            assertNotNull(signIn);
            assertEquals(PAGE, web.getUrl());
            assertNull(app.getNextStartedActivity());

            signIn.performClick();
            assertNull(app.getNextStartedActivity());
            dialogButton(AlertDialog.BUTTON_NEGATIVE);
            assertNull(app.getNextStartedActivity());
            assertNull(find(root, WebView.class, null).getUrl());
            submit(root, PAGE);
            web = find(root, WebView.class, null);
            assertTrue(override(web, LOGIN, true, true));

            find(root, Button.class, OPEN).performClick();
            dialogButton(AlertDialog.BUTTON_NEUTRAL);
            dialogButton(AlertDialog.BUTTON_POSITIVE);
            Intent handoff = app.getNextStartedActivity();
            assertNotNull(handoff);
            assertEquals("test.browser", handoff.getComponent().getPackageName());
            assertEquals("https://aivexus.pages.dev/test", handoff.getDataString());
            assertNull(handoff.getExtras());
            assertEquals(PAGE, web.getUrl());
        }
    }

    @Test public void unrelatedOriginAndSiteBoundHandlerAreRejected() {
        try (var controller = Robolectric.buildActivity(ProtectedBrowserActivity.class).setup()) {
            var activity = controller.get();
            installProbeResolver(activity, true);
            View root = activity.getWindow().getDecorView();
            submit(root, "https://example.test/");
            WebView web = find(root, WebView.class, null);
            assertTrue(override(web, LOGIN, true, true));
            find(root, Button.class, OPEN).performClick();
            assertEquals(View.GONE, ShadowAlertDialog.getLatestAlertDialog()
                .getButton(AlertDialog.BUTTON_NEUTRAL).getVisibility());
            dialogButton(AlertDialog.BUTTON_NEGATIVE);

            submit(root, PAGE);
            web = find(root, WebView.class, null);
            assertTrue(override(web, LOGIN, true, true));
            find(root, Button.class, OPEN).performClick();
            dialogButton(AlertDialog.BUTTON_NEUTRAL);
            dialogButton(AlertDialog.BUTTON_POSITIVE);
            assertNull(TestShadows.shadowOf(activity).getNextStartedActivity());
            assertEquals("Browser predefinito non disponibile",
                TestShadows.shadowOf(ShadowAlertDialog.getLatestAlertDialog()).getTitle().toString());
        }
    }

    @Test public void inAppLoginConsentKeepsTokenOutOfUiAndAllowsOnlyExactReturn() {
        try (var controller = Robolectric.buildActivity(ProtectedBrowserActivity.class).setup()) {
            var activity = controller.get();
            View root = activity.getWindow().getDecorView();
            submit(root, PAGE);
            WebView web = find(root, WebView.class, null);
            assertTrue(override(web, LOGIN, true, true));
            find(root, Button.class, OPEN).performClick();
            String message = TestShadows.shadowOf(ShadowAlertDialog.getLatestAlertDialog()).getMessage().toString();
            assertTrue(message.contains("https://aivexus-pages.cloudflareaccess.com:443"));
            assertFalse(message.contains("not-forwarded"));
            assertFalse(message.contains("private=value"));
            dialogButton(AlertDialog.BUTTON_POSITIVE);
            assertEquals(LOGIN, web.getUrl()); // One confirmed first-party GET, not a local replay of a POST.
            assertEquals("https://aivexus-pages.cloudflareaccess.com:443",
                find(root, EditText.class, null).getText().toString());
            assertNull(TestShadows.shadowOf(activity).getNextStartedActivity());

            assertTrue(override(web, "https://aivexus.pages.dev/other", true, true));
            assertTrue(override(web, "https://aivexus.pages.dev:8443/test", true, true));
            assertTrue(override(web, "https://aivexus.pages.dev/test", true, true, "POST"));
            assertNull(find(root, Button.class, OPEN));
            assertFalse(override(web, "https://aivexus.pages.dev/test?returnToken=private", true, true));
            assertTrue(override(web, LOGIN, true, true)); // No implicit return to the IdP.
            assertNull(find(root, Button.class, OPEN));
        }
    }

    @Test public void genericConsentRejectsStaleDialogsBackgroundAndPost() {
        try (var controller = Robolectric.buildActivity(ProtectedBrowserActivity.class).setup()) {
            var activity = controller.get();
            View root = activity.getWindow().getDecorView();
            String source = "https://service.test/entry";
            String next = "https://signin.test:8443/authorize?code=secret";
            submit(root, source);
            WebView web = find(root, WebView.class, null);
            assertTrue(override(web, next, true, true, "POST"));
            assertNull(find(root, Button.class, OPEN));
            assertTrue(override(web, "http://signin.test/", true, true));
            assertNull(find(root, Button.class, OPEN));
            assertTrue(override(web, next, true, true));
            find(root, Button.class, OPEN).performClick();
            var oldDialog = ShadowAlertDialog.getLatestAlertDialog();
            find(root, EditText.class, null).setText("https://unsent.test/");
            oldDialog.getButton(AlertDialog.BUTTON_POSITIVE).performClick();
            TestShadows.shadowOf(Looper.getMainLooper()).idle();
            assertEquals(source, web.getUrl());

            submit(root, source);
            controller.pause();
            assertTrue(override(web, next, true, true));
            assertNull(find(root, Button.class, OPEN));
            controller.resume();
            assertTrue(override(web, next, true, true));
            find(root, Button.class, OPEN).performClick();
            dialogButton(AlertDialog.BUTTON_POSITIVE);
            assertEquals(next, web.getUrl());
            assertFalse(override(web, source, true, true));
        }
    }

    @Test public void overlaysNeverInjectWhileBlockedOrOnPrivatePageAndBackDoesNotRestart() {
        try (var controller = Robolectric.buildActivity(ProtectedBrowserActivity.class).setup()) {
            var activity = controller.get();
            View root = activity.getWindow().getDecorView();
            submit(root, PAGE);
            WebView web = find(root, WebView.class, null);
            web.getWebViewClient().onPageCommitVisible(web, PAGE);
            String reader = TestShadows.shadowOf(web).getLastEvaluatedJavascript();
            assertNotNull(reader);
            assertTrue(reader.contains("location.href"));
            assertTrue(override(web, LOGIN, true, true));
            web.getWebViewClient().onPageFinished(web, PAGE);
            assertEquals(reader, TestShadows.shadowOf(web).getLastEvaluatedJavascript());

            find(root, Button.class, OPEN).performClick();
            dialogButton(AlertDialog.BUTTON_POSITIVE);
            web.getWebViewClient().onPageStarted(web, LOGIN, null);
            web.getWebViewClient().onPageCommitVisible(web, LOGIN);
            web.getWebViewClient().onPageFinished(web, LOGIN);
            assertEquals(reader, TestShadows.shadowOf(web).getLastEvaluatedJavascript());

            activity.onBackPressed();
            WebView replacement = find(root, WebView.class, null);
            assertNotSame(web, replacement);
            assertNull(replacement.getUrl());
            assertEquals("", find(root, EditText.class, null).getText().toString());
            assertNull(TestShadows.shadowOf(activity).getNextStartedActivity());
        }
    }

    private static void installProbeResolver(ProtectedBrowserActivity a, boolean siteBound) {
        Intent probe = new Intent(Intent.ACTION_VIEW, Uri.parse("https://example.invalid/"))
            .addCategory(Intent.CATEGORY_BROWSABLE);
        ResolveInfo result = new ResolveInfo();
        result.activityInfo = new ActivityInfo();
        result.activityInfo.packageName = "test.browser";
        result.activityInfo.name = "test.browser.BrowserActivity";
        result.activityInfo.exported = true;
        result.isDefault = true;
        result.filter = new IntentFilter(Intent.ACTION_VIEW);
        result.filter.addCategory(Intent.CATEGORY_DEFAULT);
        result.filter.addCategory(Intent.CATEGORY_BROWSABLE);
        result.filter.addDataScheme("https");
        if (siteBound) result.filter.addDataAuthority("example.invalid", null);
        TestShadows.shadowOf(a.getPackageManager()).addResolveInfoForIntent(probe, result);
    }

    private static void submit(View root, String value) {
        find(root, EditText.class, null).setText(value);
        find(root, Button.class, "Apri indirizzo").performClick();
    }

    private static void dialogButton(int which) {
        ShadowAlertDialog.getLatestAlertDialog().getButton(which).performClick();
        TestShadows.shadowOf(Looper.getMainLooper()).idle();
    }

    private static boolean override(WebView view, String url, boolean main, boolean redirect) {
        return override(view, url, main, redirect, "GET");
    }

    private static boolean override(WebView view, String url, boolean main, boolean redirect, String method) {
        return view.getWebViewClient().shouldOverrideUrlLoading(view, new WebResourceRequest() {
            @Override public Uri getUrl() { return Uri.parse(url); }
            @Override public boolean isForMainFrame() { return main; }
            @Override public boolean isRedirect() { return redirect; }
            @Override public boolean hasGesture() { return false; }
            @Override public String getMethod() { return method; }
            @Override public Map<String, String> getRequestHeaders() { return Collections.emptyMap(); }
        });
    }

    private static <T extends View> T find(View node, Class<T> type, String label) {
        if (node.getVisibility() != View.VISIBLE) return null;
        if (type.isInstance(node) && (label == null || label.contentEquals(
                node instanceof Button ? ((Button) node).getText() : node.getContentDescription())
                || label.equals(node.getContentDescription()))) return type.cast(node);
        if (node instanceof ViewGroup) {
            var group = (ViewGroup) node;
            for (int i = 0; i < group.getChildCount(); i++) {
                T match = find(group.getChildAt(i), type, label);
                if (match != null) return match;
            }
        }
        return null;
    }
}
