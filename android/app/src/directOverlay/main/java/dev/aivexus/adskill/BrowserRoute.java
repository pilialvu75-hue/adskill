package dev.aivexus.adskill;

import android.content.Context;
import android.content.Intent;
import android.content.pm.ApplicationInfo;

/** Direct ARM64 Beta renderer routing; never requests or changes Android's browser role. */
public final class BrowserRoute {
    private static final String CANDIDATE = "dev.aivexus.adskill.beta";
    private static final String EVERYDAY = "dev.aivexus.geckoprobe.EverydayBrowser";
    private BrowserRoute() {}

    static Intent everyday(Context context) {
        if (!CANDIDATE.equals(context.getPackageName())
                || (context.getApplicationInfo().flags & ApplicationInfo.FLAG_DEBUGGABLE) != 0) return null;
        // Use the actually installed native directory, not translated or advertised ABI lists.
        if (!new java.io.File(context.getApplicationInfo().nativeLibraryDir, "libxul.so").isFile()) return null;
        var intent = new Intent().setClassName(CANDIDATE, EVERYDAY);
        // Explicit component; ambiguity or a missing release module must not set a system role.
        return intent.resolveActivity(context.getPackageManager()) != null ? intent : null;
    }

    public static String internalAddress(Context context, Intent intent) {
        if (everyday(context) == null || intent == null
                || !SystemBrowserEntryActivity.SYSTEM_HTTPS.equals(intent.getAction())) return null;
        var target = InboundBrowserUrl.accepts(intent.getDataString());
        return target == null ? null : target.toASCIIString();
    }
}
