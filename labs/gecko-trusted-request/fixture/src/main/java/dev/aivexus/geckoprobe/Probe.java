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
            System.loadLibrary("brave_probe");
            var profile = new File(getFilesDir(), "synthetic");
            if (!profile.isDirectory() && !profile.mkdirs()) throw new IllegalStateException();
            try (var source = getAssets().open("cert9.db");
                 var sink = new FileOutputStream(new File(profile, "cert9.db"))) {
                source.transferTo(sink);
            }
            var runtime = GeckoRuntime.create(this, new GeckoRuntimeSettings.Builder()
                    .arguments(new String[] { "-profile", profile.getAbsolutePath() }).build());
            var view = new GeckoView(this);
            session = new GeckoSession();
            session.open(runtime);
            view.setSession(session);
            setContentView(view);
            runtime.getWebExtensionController().ensureBuiltIn(
                    "resource://android/assets/probe/", "controlled-probe@aivexus.test")
                .accept(extension -> {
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
                                if (!"/page".equals(row.optString("case"))) return GeckoResult.fromValue(null);
                                boundary.authorize(new RequestBoundary.Approved(TOP, row.optInt("tabId", -1),
                                        !"false".equals(row.optString("privateFlag")), true));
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
                        if (ready) runOnUiThread(() -> session.loadUri(TOP));
                    });
                }, error -> Log.i(TAG, "INSTALL_ERROR:" + error.getClass().getSimpleName()));
        } catch (Exception | LinkageError e) {
            Log.i(TAG, "START_ERROR:" + e.getClass().getSimpleName());
        }
    }
}
