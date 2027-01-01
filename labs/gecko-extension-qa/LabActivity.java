package dev.aivexus.extensionqa;

import android.app.Activity;
import android.os.Bundle;
import android.net.Uri;
import android.util.Log;
import org.mozilla.geckoview.GeckoRuntime;
import org.mozilla.geckoview.GeckoRuntimeSettings;
import org.mozilla.geckoview.WebExtension;
import org.mozilla.geckoview.WebExtensionController;
import java.io.File;
import java.io.FileOutputStream;
import java.nio.charset.StandardCharsets;
import java.util.zip.ZipEntry;
import java.util.zip.ZipOutputStream;

/** Disposable signature validation canary. No production code, no external add-on. */
public final class LabActivity extends Activity {
    private static final String TAG = "EXTENSION_QA";
    private static final String ID = "unsigned-fixture@extensionqa.invalid";
    private GeckoRuntime runtime;

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        try {
            File profile = new File(getFilesDir(), "disposable");
            if (!profile.mkdir()) throw new IllegalStateException("Profile not fresh");
            File xpi = new File(getFilesDir(), "unsigned.xpi");
            try (ZipOutputStream zip = new ZipOutputStream(new FileOutputStream(xpi))) {
                zip.putNextEntry(new ZipEntry("manifest.json"));
                zip.write(("{\"manifest_version\":2,\"name\":\"Unsigned QA fixture\","
                    + "\"version\":\"1.0\",\"browser_specific_settings\":{\"gecko\":{\"id\":\""
                    + ID + "\",\"strict_min_version\":\"128.0\"}}}").getBytes(StandardCharsets.UTF_8));
                zip.closeEntry();
            }
            runtime = GeckoRuntime.create(this, new GeckoRuntimeSettings.Builder()
                .configFilePath(new File(getFilesDir(), "nonexistent-runtime-config.yaml").getAbsolutePath())
                .arguments(new String[]{"-profile", profile.getAbsolutePath()}).build());
            WebExtensionController ctrl = runtime.getWebExtensionController();
            // No prompt delegate: do not approve any permission or install any add-on.
            ctrl.install(Uri.fromFile(xpi).toString()).accept(
                ext -> Log.e(TAG, "RESULT_FAIL unexpected_install"),
                error -> {
                    if (!(error instanceof WebExtension.InstallException)
                        || ((WebExtension.InstallException) error).code !=
                        WebExtension.InstallException.ErrorCodes.ERROR_SIGNEDSTATE_REQUIRED) {
                        Log.e(TAG, "RESULT_FAIL non_signature_rejection", error);
                        return;
                    }
                    ctrl.list().accept(list -> {
                        if (list.stream().anyMatch(extension -> ID.equals(extension.id))) {
                            Log.e(TAG, "RESULT_FAIL unsigned_in_list");
                        } else {
                            Log.i(TAG, "RESULT_PASS unsigned_signature_rejected_and_absent");
                        }
                    }, e -> Log.e(TAG, "RESULT_FAIL list", e));
                });
        } catch (Exception e) {
            Log.e(TAG, "RESULT_FAIL setup", e);
        }
    }
}
