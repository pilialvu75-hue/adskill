package dev.aivexus.geckoprobe;

import android.content.Context;
import java.io.File;
import org.mozilla.geckoview.GeckoRuntime;
import org.mozilla.geckoview.GeckoRuntimeSettings;

/** Normal renderer: stock trust, dedicated profile, one runtime per process. */
final class EverydayRuntime {
    private static GeckoRuntime runtime;
    static GeckoRuntime open(Context app) {
        if (runtime != null) return runtime;
        File profile = new File(app.getFilesDir(), "everyday");
        if (!profile.isDirectory() && !profile.mkdirs()) return null;
        runtime = GeckoRuntime.create(app,new GeckoRuntimeSettings.Builder()
                .configFilePath(new File(app.getFilesDir(),"internal-runtime-config-unset.yaml").getAbsolutePath())
                .arguments(new String[]{"-profile",profile.getAbsolutePath()}).build());
        return runtime;
    }
}
