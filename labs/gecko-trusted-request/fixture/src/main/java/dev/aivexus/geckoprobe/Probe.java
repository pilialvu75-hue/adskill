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
    private static native int runMatcher(int testCase);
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
                            Log.i(TAG, row.toString());
                            int which = switch (row.optString("case")) {
                                case "/denied.js" -> 1;
                                case "/denied-exception.js" -> 2;
                                default -> 0;
                            };
                            // Only test IDs leave the Gecko callback; verify the
                            // browser-owned labels before consulting the engine.
                            if (which == 0 || !row.optString("origin").equals("top")
                                    || !row.optString("document").equals("top")
                                    || !row.optString("frame").equals("top")
                                    || !row.optString("parent").equals("none")
                                    || !row.optString("tab").equals("stable")
                                    || !row.optString("type").equals("script")
                                    || !row.optString("method").equals("GET")
                                    || !row.optString("privateFlag").equals("false")
                                    || row.optBoolean("redirected", true))
                                return GeckoResult.fromValue(null);
                            GeckoResult<Object> decision = new GeckoResult<>();
                            try {
                                work.execute(() -> {
                                    long start = System.nanoTime();
                                    int verdict = runMatcher(which);
                                    long micros = (System.nanoTime() - start) / 1000;
                                    Log.i(TAG, "matcher fixture=" + which + " result=" + verdict
                                            + " callback_us=" + micros);
                                    runOnUiThread(() -> decision.complete(verdict == 1));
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
                        int started = runMatcher(0);
                        boolean ready = false;
                        // The bounded matcher constructs its engine off-thread.
                        // A bounded warmup avoids claiming protection while cold.
                        for (int attempt = 0; started == 1 && attempt < 20; attempt++) {
                            int match = runMatcher(1);
                            if (match == 1 && runMatcher(2) == 0) { ready = true; break; }
                            if (match == 0) break;
                            android.os.SystemClock.sleep(10);
                        }
                        long after = android.os.Debug.getPss();
                        Log.i(TAG, "matcher startup=" + started + " ready=" + ready
                                + " startup_us=" + (System.nanoTime() - start) / 1000
                                + " app_pss_before_kib=" + before + " after_kib=" + after
                                + " (snapshots, not peak)");
                        if (ready) runOnUiThread(() -> session.loadUri("https://localhost:18443/page"));
                    });
                }, error -> Log.i(TAG, "INSTALL_ERROR:" + error.getClass().getSimpleName()));
        } catch (Exception | LinkageError e) {
            Log.i(TAG, "START_ERROR:" + e.getClass().getSimpleName());
        }
    }
}
