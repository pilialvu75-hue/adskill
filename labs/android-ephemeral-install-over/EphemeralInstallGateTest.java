package dev.aivexus.adskill;

import android.app.Activity;
import android.content.Intent;
import androidx.test.platform.app.InstrumentationRegistry;
import org.junit.Test;
import static org.junit.Assert.*;
import java.io.*;
import java.lang.reflect.InvocationTargetException;

public class EphemeralInstallGateTest {
    private File fixture(String name, Activity activity) throws Exception {
        File path = new File(activity.getCacheDir(), name + ".apk");
        var ui = InstrumentationRegistry.getInstrumentation().getUiAutomation();
        try (var in = new android.os.ParcelFileDescriptor.AutoCloseInputStream(
                ui.executeShellCommand("cat /data/local/tmp/ads-fixture-" + name + ".apk"));
             var out = new FileOutputStream(path)) {
            byte[] b = new byte[8192];
            for (int n; (n = in.read(b)) != -1;) out.write(b, 0, n);
        }
        return path;
    }

    @Test public void realAndroidArchiveValidation() throws Exception {
        var instrumentation = InstrumentationRegistry.getInstrumentation();
        var intent = new Intent(instrumentation.getTargetContext(), MainActivity.class)
            .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
        Activity activity = instrumentation.startActivitySync(intent);
        var validate = UpdateClient.class.getDeclaredMethod("verifyUpdateIdentity",
            Activity.class, File.class, String.class);
        validate.setAccessible(true);
        var good = fixture("good", activity);
        validate.invoke(null, activity, good, "0.1.25-beta1");
        assertFalse(EngineUpdatePackage.hasRendererFor(good, "x86_64"));
        for (String name : new String[]{"wrong", "same", "older", "unsigned", "good"}) {
            File candidate = fixture(name, activity);
            String expected = name.equals("good") ? "0.1.26-beta1" : "0.1.25-beta1";
            try {
                validate.invoke(null, activity, candidate, expected);
                fail("rejected metadata accepted: " + name);
            } catch (InvocationTargetException e) {
                assertTrue("Unexpected rejection cause: " + e.getCause(), e.getCause() instanceof SecurityException);
            }
        }
        instrumentation.runOnMainSync(activity::finish);
    }
}
