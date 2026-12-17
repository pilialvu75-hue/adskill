package dev.aivexus.adskill;

import static org.junit.Assert.*;
import android.accessibilityservice.AccessibilityServiceInfo;
import android.app.Instrumentation;
import android.app.UiAutomation;
import android.content.BroadcastReceiver;
import android.content.ComponentName;
import android.content.Context;
import android.content.Intent;
import android.content.IntentFilter;
import android.graphics.Rect;
import android.os.Bundle;
import android.os.ParcelFileDescriptor;
import android.os.SystemClock;
import android.provider.Settings;
import android.view.View;
import android.view.ViewGroup;
import android.view.accessibility.AccessibilityNodeInfo;
import android.view.autofill.AutofillManager;
import android.widget.Button;
import android.widget.EditText;
import androidx.test.ext.junit.runners.AndroidJUnit4;
import androidx.test.platform.app.InstrumentationRegistry;
import java.io.IOException;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.TimeUnit;
import org.junit.Test;
import org.junit.runner.RunWith;

@RunWith(AndroidJUnit4.class)
public final class BrowserPasswordAutofillInstrumentedTest {
    private static final String URL = "https://127.0.0.1:18443/login";

    @Test public void operatingSystemSavesAndRefillsSyntheticWebLogin() throws Exception {
        Instrumentation test = InstrumentationRegistry.getInstrumentation();
        Context app = test.getTargetContext();
        UiAutomation ui = test.getUiAutomation();
        var expectedService = new ComponentName(test.getContext().getPackageName(),
            FixtureWebAutofillService.class.getName());
        String selected = Settings.Secure.getString(app.getContentResolver(), "autofill_service");
        assertNotNull("Select the lab-only AutofillService on an isolated emulator first.", selected);
        assertTrue("Fixture must never use a real password provider.",
            expectedService.equals(ComponentName.unflattenFromString(selected)));
        var access = ui.getServiceInfo();
        access.flags |= AccessibilityServiceInfo.FLAG_RETRIEVE_INTERACTIVE_WINDOWS
            | AccessibilityServiceInfo.FLAG_REPORT_VIEW_IDS;
        ui.setServiceInfo(access);
        var saveOffered = new CountDownLatch(1);
        var saved = new CountDownLatch(1);
        var fillOffered = new CountDownLatch(1);
        BroadcastReceiver events = new BroadcastReceiver() {
            @Override public void onReceive(Context context, Intent intent) {
                String stage = intent.getStringExtra("stage");
                if ("save_offered".equals(stage)) saveOffered.countDown();
                if ("fixture_saved".equals(stage)) saved.countDown();
                if ("fill_offered".equals(stage)) fillOffered.countDown();
            }
        };
        if (android.os.Build.VERSION.SDK_INT >= 33) {
            app.registerReceiver(events, new IntentFilter(FixtureWebAutofillService.EVENT), Context.RECEIVER_EXPORTED);
        } else {
            app.registerReceiver(events, new IntentFilter(FixtureWebAutofillService.EVENT));
        }
        ProtectedBrowserActivity activity = null;
        try {
            app.getSharedPreferences("private_browser_history", Context.MODE_PRIVATE).edit()
                .remove("android_password_autofill_enabled").commit();
            activity = (ProtectedBrowserActivity) test.startActivitySync(
                new Intent(app, ProtectedBrowserActivity.class).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK));
            var activityManager = activity.getSystemService(AutofillManager.class);
            assertNotNull(activityManager);
            awaitFixtureProvider(activityManager, expectedService);
            open(test, activity, URL);
            waitVisible(ui, "ADS Kill QA login");

            tap(ui, "Menu del browser");
            tap(ui, "Pagina e zoom");
            tap(ui, "Password e compilazione automatica");
            tap(ui, "Attiva");

            tapFixtureField(test, activity, ui, false);
            assertTrue("No native save response for the synthetic HTTPS form", saveOffered.await(12, TimeUnit.SECONDS));
            typeFixtureField(test, activity, ui, false, FixtureWebAutofillService.USER);
            tapFixtureField(test, activity, ui, true);
            typeFixtureField(test, activity, ui, true, FixtureWebAutofillService.PASSWORD);
            tap(ui, "Fixture sign in");
            try {
                tap(ui, "android:id/autofill_save_yes");
            } catch (AssertionError missingPrompt) {
                var reached = new java.util.concurrent.atomic.AtomicBoolean();
                ProtectedBrowserActivity current = activity;
                test.runOnMainSync(() -> {
                    var web = findView(current.getWindow().getDecorView(), android.webkit.WebView.class, null);
                    reached.set(web != null && "https://127.0.0.1:18443/success".equals(web.getUrl()));
                });
                throw new AssertionError("Native Save button absent; fixture login navigated to success="
                    + reached.get(), missingPrompt);
            }
            assertTrue("Native service did not receive the synthetic save", saved.await(12, TimeUnit.SECONDS));
            waitVisible(ui, "Fixture login succeeded");

            tap(ui, "Sign out of fixture"); // require a new login; a session cookie is not Autofill proof
            tapFixtureField(test, activity, ui, false);
            assertTrue("No saved synthetic dataset was offered", fillOffered.await(12, TimeUnit.SECONDS));
            tap(ui, FixtureWebAutofillService.ACCOUNT);
            // After Autofill, a keyboard may stay open; only dismiss it when actually visible.
            if (find(ui.getRootInActiveWindow(), "Fixture sign in") == null) shell(ui, "input keyevent 4");
            tap(ui, "Fixture sign in");
            waitVisible(ui, "Fixture login succeeded"); // server rechecks both dummy values
        } finally {
            if (activity != null) {
                ProtectedBrowserActivity current = activity;
                test.runOnMainSync(current::finish);
            }
            app.unregisterReceiver(events);
        }
    }

    private static void awaitFixtureProvider(AutofillManager manager, ComponentName expected) {
        long deadline = SystemClock.elapsedRealtime() + 15000;
        do {
            ComponentName selected = manager.getAutofillServiceComponentName();
            if (selected != null && !expected.equals(selected))
                throw new AssertionError("Fixture must never use a real password provider.");
            if (expected.equals(selected) && manager.isEnabled()) return;
            SystemClock.sleep(150);
        } while (SystemClock.elapsedRealtime() < deadline);
        throw new AssertionError("The Android fixture AutofillService was not enabled for the browser activity.");
    }

    // Compare only fixed synthetic values; never read fields back out of the fixture renderer.
    private static void typeFixtureField(Instrumentation test, ProtectedBrowserActivity activity,
            UiAutomation ui, boolean password, String value) throws Exception {
        String id = password ? "password" : "user";
        String node = "document.getElementById(" + org.json.JSONObject.quote(id) + ")";
        assertTrue("Synthetic editor did not gain input focus: " + id,
            awaitFixtureBoolean(test, activity, "document.activeElement === " + node));
        shell(ui, "input text " + value);
        String matches = node + "?.value === " + org.json.JSONObject.quote(value);
        if (!awaitFixtureBoolean(test, activity, matches)) {
            // Accessibility supplies the fixed dummy text via WebView's native input action,
            // not via script. The real saved-password flow below never uses this fallback.
            var editors = new java.util.ArrayList<AccessibilityNodeInfo>();
            findEditors(ui.getRootInActiveWindow(), password, editors);
            assertEquals("Expected one synthetic editor for native text action", 1, editors.size());
            var args = new Bundle();
            args.putCharSequence(AccessibilityNodeInfo.ACTION_ARGUMENT_SET_TEXT_CHARSEQUENCE, value);
            assertTrue("The synthetic editor rejected native ACTION_SET_TEXT",
                editors.get(0).performAction(AccessibilityNodeInfo.ACTION_SET_TEXT, args));
        }
        assertTrue("Synthetic input did not reach expected field: " + id,
            awaitFixtureBoolean(test, activity, matches));
    }

    private static boolean awaitFixtureBoolean(Instrumentation test, ProtectedBrowserActivity activity,
            String expression) throws InterruptedException {
        long deadline = SystemClock.elapsedRealtime() + 1800;
        do {
            if ("true".equals(fixtureScript(test, activity, expression))) return true;
            SystemClock.sleep(120);
        } while (SystemClock.elapsedRealtime() < deadline);
        return false;
    }

    private static String fixtureScript(Instrumentation test, ProtectedBrowserActivity activity,
            String expression) throws InterruptedException {
        var complete = new CountDownLatch(1);
        var result = new java.util.concurrent.atomic.AtomicReference<String>();
        test.runOnMainSync(() -> {
            var web = findView(activity.getWindow().getDecorView(), android.webkit.WebView.class, null);
            assertNotNull(web);
            assertEquals("Fixture renderer changed unexpectedly", URL, web.getUrl());
            web.evaluateJavascript(expression, response -> {
                result.set(response);
                complete.countDown();
            });
        });
        assertTrue("Fixture renderer did not respond", complete.await(6, TimeUnit.SECONDS));
        return result.get();
    }

    private static void open(Instrumentation test, ProtectedBrowserActivity activity, String url) {
        test.runOnMainSync(() -> {
            View root = activity.getWindow().getDecorView();
            EditText address = findView(root, EditText.class, "Cerca o digita un URL");
            Button go = findView(root, Button.class, "Apri indirizzo");
            assertNotNull(address);
            assertNotNull(go);
            address.setText(url);
            go.performClick();
        });
        test.waitForIdleSync();
    }

    private static void tap(UiAutomation ui, String label) throws IOException {
        tapNode(ui, waitVisible(ui, label), label);
    }

    private static void tapNode(UiAutomation ui, AccessibilityNodeInfo node, String label) throws IOException {
        Rect bounds = new Rect();
        node.getBoundsInScreen(bounds);
        assertFalse("Empty tap bounds for " + label, bounds.isEmpty());
        shell(ui, "input tap " + bounds.centerX() + " " + bounds.centerY());
    }

    private static void tapFixtureField(Instrumentation test, ProtectedBrowserActivity activity,
            UiAutomation ui, boolean password) throws Exception {
        waitVisible(ui, "ADS Kill QA login");
        test.runOnMainSync(() -> {
            var web = findView(activity.getWindow().getDecorView(), android.webkit.WebView.class, null);
            assertNotNull(web);
            assertEquals("Fixture renderer changed unexpectedly before tapping the login field", URL, web.getUrl());
        });
        String role = password ? "fixture password editor" : "fixture username editor";
        long deadline = SystemClock.elapsedRealtime() + 7000;
        do {
            var matches = new java.util.ArrayList<AccessibilityNodeInfo>();
            findEditors(ui.getRootInActiveWindow(), password, matches);
            if (matches.size() == 1) {
                tapNode(ui, matches.get(0), role);
                String id = password ? "password" : "user";
                String selected = "document.activeElement?.id === " + org.json.JSONObject.quote(id);
                if (!awaitFixtureBoolean(test, activity, selected)) {
                    // The focused fixture's CSS center is a fallback for inconsistent Android
                    // accessibility bounds while the IME/window insets are changing.
                    String rect = fixtureScript(test, activity,
                        "(()=>{const r=document.getElementById(" + org.json.JSONObject.quote(id)
                        + ").getBoundingClientRect(),v=window.visualViewport;"
                        + "return [(r.left+r.width/2-v.offsetLeft)/v.width,"
                        + "(r.top+r.height/2-v.offsetTop)/v.width];})()");
                    var normalized = new org.json.JSONArray(rect);
                    int[] xy = new int[2];
                    test.runOnMainSync(() -> {
                        var web = findView(activity.getWindow().getDecorView(), android.webkit.WebView.class, null);
                        web.getLocationOnScreen(xy);
                        xy[0] += (int) (normalized.optDouble(0) * web.getWidth());
                        xy[1] += (int) (normalized.optDouble(1) * web.getWidth());
                    });
                    shell(ui, "input tap " + xy[0] + " " + xy[1]);
                    assertTrue("Synthetic DOM hit failed to focus editor",
                        awaitFixtureBoolean(test, activity, selected));
                }
                return;
            }
            assertTrue("Multiple accessible " + role + " nodes on synthetic page", matches.size() < 2);
            SystemClock.sleep(120);
        } while (SystemClock.elapsedRealtime() < deadline);
        throw new AssertionError("Could not find accessible " + role);
    }

    private static void findEditors(AccessibilityNodeInfo node, boolean password,
            java.util.List<AccessibilityNodeInfo> result) {
        if (node == null) return;
        // Chromium may not expose an HTML <label> as the editor's text/description.
        // On this verified fixture only, use the actual editor role; exclude native address chrome.
        if (node.isVisibleToUser() && node.isEditable() && node.isPassword() == password
                && !labelEquals(node.getContentDescription(), "Cerca o digita un URL"))
            result.add(node);
        for (int i = 0; i < node.getChildCount(); i++)
            findEditors(node.getChild(i), password, result);
    }

    private static AccessibilityNodeInfo waitVisible(UiAutomation ui, String label) {
        long deadline = SystemClock.elapsedRealtime() + 12000;
        do {
            // Search all interactive windows, including platform Autofill UI overlays.
            AccessibilityNodeInfo found = find(ui.getRootInActiveWindow(), label);
            if (found != null) return found;
            for (var window : ui.getWindows()) {
                found = find(window.getRoot(), label);
                if (found != null) return found;
            }
            SystemClock.sleep(120);
        } while (SystemClock.elapsedRealtime() < deadline);
        throw new AssertionError("Could not find synthetic test control: " + label);
    }

    private static AccessibilityNodeInfo find(AccessibilityNodeInfo node, String label) {
        if (node == null) return null;
        if (node.isVisibleToUser() && (labelEquals(node.getText(), label)
                || labelEquals(node.getContentDescription(), label)
                || (label.startsWith("android:id/") && label.equals(node.getViewIdResourceName())))) return node;
        for (int i = 0; i < node.getChildCount(); i++) {
            AccessibilityNodeInfo found = find(node.getChild(i), label);
            if (found != null) return found;
        }
        return null;
    }

    private static boolean labelEquals(CharSequence text, String label) {
        return text != null && label.equalsIgnoreCase(text.toString());
    }

    private static void shell(UiAutomation ui, String command) throws IOException {
        try (var stdout = new ParcelFileDescriptor.AutoCloseInputStream(ui.executeShellCommand(command))) {
            while (stdout.read() != -1) { /* Synthetic input and tap commands need no output. */ }
        }
    }

    private static <T extends View> T findView(View view, Class<T> type, String label) {
        if (type.isInstance(view) && (label == null || labelEquals(view.getContentDescription(), label)))
            return type.cast(view);
        if (view instanceof ViewGroup group) {
            for (int i = 0; i < group.getChildCount(); i++) {
                T child = findView(group.getChildAt(i), type, label);
                if (child != null) return child;
            }
        }
        return null;
    }
}
