package dev.aivexus.geckoprobe;

/** Debug APK only. Launches the exact normal browser Activity without forwarding external data. */
public final class ProtectedBrowserQaEntry extends android.app.Activity {
    @Override protected void onCreate(android.os.Bundle state) {
        super.onCreate(state);
        if (getPackageName().endsWith(".bravelab")
                && (getApplicationInfo().flags & android.content.pm.ApplicationInfo.FLAG_DEBUGGABLE) != 0)
            startActivity(new android.content.Intent().setClassName(getPackageName(),
                    getIntent().getBooleanExtra("everyday_qa", false)
                            && new java.io.File(getFilesDir(), "everyday-controlled-https/run-controlled").isFile()
                            ? "dev.aivexus.geckoprobe.EverydayBrowser"
                            : "dev.aivexus.adskill.ProtectedBrowserActivity"));
        finish();
    }
}
