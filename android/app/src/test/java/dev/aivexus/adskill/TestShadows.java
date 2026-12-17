package dev.aivexus.adskill;

import android.app.Activity;
import android.app.AlertDialog;
import android.app.Application;
import android.content.pm.PackageManager;
import android.os.Looper;
import android.webkit.WebView;
import org.robolectric.shadow.api.Shadow;
import org.robolectric.shadows.ShadowActivity;
import org.robolectric.shadows.ShadowAlertDialog;
import org.robolectric.shadows.ShadowApplication;
import org.robolectric.shadows.ShadowLooper;
import org.robolectric.shadows.ShadowPackageManager;
import org.robolectric.shadows.ShadowWebView;

/** Keep API-35 test shadows without loading legacy Android types removed from SDK 37 stubs. */
final class TestShadows {
    static ShadowActivity shadowOf(Activity instance) { return Shadow.extract(instance); }
    static ShadowAlertDialog shadowOf(AlertDialog instance) { return Shadow.extract(instance); }
    static ShadowApplication shadowOf(Application instance) { return Shadow.extract(instance); }
    static ShadowLooper shadowOf(Looper instance) { return Shadow.extract(instance); }
    static ShadowPackageManager shadowOf(PackageManager instance) { return Shadow.extract(instance); }
    static ShadowWebView shadowOf(WebView instance) { return Shadow.extract(instance); }
}
