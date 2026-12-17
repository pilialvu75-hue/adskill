package dev.aivexus.geckoprobe;

import android.app.Activity;
import android.os.Bundle;
import android.util.Log;
import org.mozilla.geckoview.*;
import java.io.File;
import java.io.FileOutputStream;

public final class Probe extends Activity {
    private static final String TAG = "ADSKILL_GECKO";
    private GeckoSession session;
    private static GeckoRuntime fixtureRuntime;
    private android.widget.EditText address;
    private volatile boolean rendererReady;
    private int observedMainTab = -1;
    private boolean toolbarNavigation;
    private static final String TOP = "https://localhost:18443/page";
    private static final String COLLECTOR = "https://localhost:18444";
    private static native int startMatcher();
    private static native int runMatcher(String target, String source, int kind);
    private final RequestBoundary boundary = new RequestBoundary(true);
    private final java.util.concurrent.ThreadPoolExecutor work = new java.util.concurrent.ThreadPoolExecutor(
            1, 1, 0, java.util.concurrent.TimeUnit.MILLISECONDS,
            new java.util.concurrent.ArrayBlockingQueue<>(4));

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        try {
            Log.i(TAG, "START_ACTIVITY");
            System.loadLibrary("brave_probe");
            Log.i(TAG, "NATIVE_LOADED");
            if (fixtureRuntime == null) {
                var context = getApplicationContext();
                var profile = new File(context.getFilesDir(), "synthetic");
                if (!profile.isDirectory() && !profile.mkdirs()) throw new IllegalStateException();
                try (var source = context.getAssets().open("cert9.db");
                     var sink = new FileOutputStream(new File(profile, "cert9.db"))) {
                    source.transferTo(sink);
                }
                fixtureRuntime = GeckoRuntime.create(context, new GeckoRuntimeSettings.Builder()
                        .arguments(new String[] { "-profile", profile.getAbsolutePath() }).build());
            }
            var runtime = fixtureRuntime;
            var view = new GeckoView(this);
            session = new GeckoSession();
            session.open(runtime);
            Log.i(TAG, "SESSION_OPEN");
            view.setSession(session);
            var shell = new android.widget.LinearLayout(this);
            shell.setOrientation(android.widget.LinearLayout.VERTICAL);
            getWindow().setSoftInputMode(android.view.WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE);
            if (android.os.Build.VERSION.SDK_INT >= 30) {
                getWindow().setDecorFitsSystemWindows(false);
                shell.setOnApplyWindowInsetsListener((v, insets) -> {
                    var bounds = insets.getInsets(android.view.WindowInsets.Type.systemBars()
                            | android.view.WindowInsets.Type.displayCutout() | android.view.WindowInsets.Type.ime());
                    v.setPadding(bounds.left, bounds.top, bounds.right, bounds.bottom);
                    return android.view.WindowInsets.CONSUMED;
                });
            } else shell.setFitsSystemWindows(true);
            var tools = new android.widget.LinearLayout(this);
            address = dev.aivexus.adskill.BrowserAddressToolbar.attach(this, tools, this::openFromToolbar);
            shell.addView(tools);
            shell.addView(view, new android.widget.LinearLayout.LayoutParams(-1, 0, 1));
            setContentView(shell);
            address.setEnabled(false);
            session.setNavigationDelegate(new GeckoSession.NavigationDelegate() {
                @Override public GeckoResult<AllowOrDeny> onLoadRequest(
                        GeckoSession source, GeckoSession.NavigationDelegate.LoadRequest request) {
                    if (source != session || !toolbarNavigation || !TOP.equals(request.uri))
                        return GeckoResult.deny();
                    return GeckoResult.allow();
                }
            });
            session.setProgressDelegate(new GeckoSession.ProgressDelegate() {
                @Override public void onPageStop(GeckoSession source, boolean success) {
                    if (source == session && success && toolbarNavigation && observedMainTab >= 0) {
                        boundary.authorize(new RequestBoundary.Approved(TOP, observedMainTab, false, true));
                        Log.i(TAG, "COMMITTED_TOOLBAR_DOCUMENT");
                    } else boundary.invalidate();
                }
            });
            runtime.getWebExtensionController().ensureBuiltIn(
                    "resource://android/assets/probe/", "controlled-probe@aivexus.test")
                .accept(extension -> {
                    if (isDestroyed()) return;
                    Log.i(TAG, "EXTENSION_READY");
                    extension.setMessageDelegate(new WebExtension.MessageDelegate() {
                        @Override public GeckoResult<Object> onMessage(String app, Object payload,
                                WebExtension.MessageSender sender) {
                            if (!"probe".equals(app) || !(payload instanceof org.json.JSONObject row))
                                return GeckoResult.fromValue(null);
                            // Only the fixture labels, never raw request URLs, are logged.
                            var labels = new org.json.JSONObject();
                            for (String key : new String[] {"case", "type", "method", "frame", "parent",
                                    "origin", "document", "tab", "redirected", "privateFlag"})
                                try { labels.put(key, row.opt(key)); } catch (org.json.JSONException ignored) {}
                            Log.i(TAG, labels.toString());
                            if ("main_frame".equals(row.optString("type"))) {
                                boundary.invalidate();
                                if (toolbarNavigation && TOP.equals(row.optString("rawTarget"))
                                        && "false".equals(row.optString("privateFlag")))
                                    observedMainTab = row.optInt("tabId", -1);
                                else observedMainTab = -1;
                                return GeckoResult.fromValue(null);
                            }
                            RequestBoundary.Kind kind = switch (row.optString("type")) {
                                case "script" -> RequestBoundary.Kind.SCRIPT;
                                case "image" -> RequestBoundary.Kind.IMAGE;
                                case "stylesheet" -> RequestBoundary.Kind.STYLESHEET;
                                default -> null;
                            };
                            var input = boundary.forMatcher(new RequestBoundary.Request(
                                    row.optString("rawTarget"), row.optString("rawDocument"), row.optString("rawOrigin"),
                                    kind, row.optString("method"), row.optInt("tabId", -1), row.optInt("frameId", -2),
                                    row.optInt("parentFrameId", -2), !"false".equals(row.optString("privateFlag")),
                                    row.optBoolean("redirected", true)));
                            if (input == null) return GeckoResult.fromValue(null);
                            int which = switch (row.optString("case")) {
                                case "/denied.js" -> 1;
                                case "/denied-exception.js" -> 2;
                                default -> 0;
                            };
                            GeckoResult<Object> decision = new GeckoResult<>();
                            try {
                                work.execute(() -> {
                                    long start = System.nanoTime();
                                    int verdict = boundary.current(input)
                                        ? runMatcher(input.target(), input.source(), input.kind().ordinal()) : -1;
                                    long micros = (System.nanoTime() - start) / 1000;
                                    Log.i(TAG, "matcher fixture=" + which + " result=" + verdict
                                            + " callback_us=" + micros);
                                    runOnUiThread(() -> decision.complete(verdict == 1 && boundary.current(input)));
                                });
                            } catch (java.util.concurrent.RejectedExecutionException busy) {
                                return GeckoResult.fromValue(null);
                            }
                            return decision;
                        }
                    }, "probe");
                    work.execute(() -> {
                        long before = android.os.Debug.getPss();
                        long start = System.nanoTime();
                        int started = startMatcher();
                        boolean ready = false;
                        // The bounded matcher constructs its engine off-thread.
                        // A bounded warmup avoids claiming protection while cold.
                        for (int attempt = 0; started == 1 && attempt < 20; attempt++) {
                            int match = runMatcher(COLLECTOR + "/denied.js", TOP, 0);
                            if (match == 1 && runMatcher(COLLECTOR + "/denied-exception.js", TOP, 0) == 0) { ready = true; break; }
                            if (match == 0) break;
                            android.os.SystemClock.sleep(10);
                        }
                        long after = android.os.Debug.getPss();
                        Log.i(TAG, "matcher startup=" + started + " ready=" + ready
                                + " startup_us=" + (System.nanoTime() - start) / 1000
                                + " app_pss_before_kib=" + before + " after_kib=" + after
                                + " (snapshots, not peak)");
                        boundary.ready(ready);
                        rendererReady = ready;
                        if (ready) runOnUiThread(() -> {
                            address.setEnabled(true);
                            Log.i(TAG, "BRAVE_TOOLBAR_READY");
                        });
                    });
                }, error -> Log.i(TAG, "INSTALL_ERROR:" + error.getClass().getSimpleName()));
        } catch (Exception | LinkageError e) {
            Log.e(TAG, "START_ERROR:" + e.getClass().getSimpleName(), e);
        }
    }
    private void openFromToolbar() {
        if (!rendererReady || toolbarNavigation || !TOP.equals(address.getText().toString())) return;
        boundary.invalidate();
        observedMainTab = -1;
        toolbarNavigation = true;
        address.clearFocus();
        getSystemService(android.view.inputmethod.InputMethodManager.class)
                .hideSoftInputFromWindow(address.getWindowToken(), 0);
        session.loadUri(TOP);
        Log.i(TAG, "NAVIGATION_FROM_TOOLBAR");
    }

    @Override protected void onDestroy() {
        rendererReady = false;
        boundary.ready(false);
        work.shutdownNow();
        if (session != null) session.close();
        super.onDestroy();
    }
}
