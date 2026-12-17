package dev.aivexus.geckoprobe;

/** Debug APK only. Launches the exact normal browser Activity without forwarding external data. */
public final class ProtectedBrowserQaEntry extends android.app.Activity {
    @Override protected void onCreate(android.os.Bundle state) {
        super.onCreate(state);
        if (getPackageName().endsWith(".bravelab")
                && (getApplicationInfo().flags & android.content.pm.ApplicationInfo.FLAG_DEBUGGABLE) != 0)
            startActivity(new android.content.Intent().setClassName(getPackageName(),
                    "dev.aivexus.adskill.ProtectedBrowserActivity"));
        finish();
    }
}
