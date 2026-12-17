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
            shell(ui, "input text " + FixtureWebAutofillService.USER);
            assertFixtureField(test, activity, "user", FixtureWebAutofillService.USER);
            tapFixtureField(test, activity, ui, true);
            shell(ui, "input text " + FixtureWebAutofillService.PASSWORD);
            assertFixtureField(test, activity, "password", FixtureWebAutofillService.PASSWORD);
            shell(ui, "input keyevent 4"); // hide the IME so the submit button is visible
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

    // Fixture-only diagnostic. Compare fixed synthetic test strings in the loopback
    // renderer, return booleans only. No app/runtime code reads any form data.
    private static void assertFixtureField(Instrumentation test, ProtectedBrowserActivity activity,
            String id, String expected) throws InterruptedException {
        var complete = new CountDownLatch(1);
        var matches = new java.util.concurrent.atomic.AtomicBoolean();
        test.runOnMainSync(() -> {
            var web = findView(activity.getWindow().getDecorView(), android.webkit.WebView.class, null);
            assertNotNull(web);
            assertEquals("Fixture renderer changed unexpectedly before typing", URL, web.getUrl());
            web.evaluateJavascript("document.getElementById(" + org.json.JSONObject.quote(id)
                    + ")?.value === " + org.json.JSONObject.quote(expected), response -> {
                matches.set("true".equals(response));
                complete.countDown();
            });
        });
        assertTrue("Fixture field diagnostic timed out", complete.await(6, TimeUnit.SECONDS));
        assertTrue("Synthetic input did not reach expected field: " + id, matches.get());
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
