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

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        try {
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
                            if ("probe".equals(app) && payload instanceof org.json.JSONObject) {
                                Log.i(TAG, payload.toString());
                            }
                            return GeckoResult.fromValue(null);
                        }
                    }, "probe");
                    session.loadUri("https://localhost:18443/page");
                }, error -> Log.i(TAG, "INSTALL_ERROR:" + error.getClass().getSimpleName()));
        } catch (Exception e) {
            Log.i(TAG, "START_ERROR:" + e.getClass().getSimpleName());
        }
    }
}
