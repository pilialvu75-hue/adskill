package dev.aivexus.adskill;

import android.content.Intent;
import android.content.IntentFilter;
import android.content.pm.PackageManager;
import android.content.pm.ResolveInfo;
import android.net.Uri;

/** Route only to a general-purpose default HTTPS browser, never a site-specific app. */
final class ExternalSignInBrowser {
    private static final String BROWSER_PROBE = "https://example.invalid/";

    private ExternalSignInBrowser() {}

    private static Intent view(String url) {
        return new Intent(Intent.ACTION_VIEW, Uri.parse(url)).addCategory(Intent.CATEGORY_BROWSABLE);
    }

    static Intent create(PackageManager packages, String url, String ownPackage) {
        ResolveInfo result = packages.resolveActivity(view(BROWSER_PROBE),
            PackageManager.MATCH_DEFAULT_ONLY | PackageManager.GET_RESOLVED_FILTER);
        if (result == null || result.activityInfo == null || !result.activityInfo.exported
                || ownPackage.equals(result.activityInfo.packageName)) return null;
        IntentFilter filter = result.filter;
        if (filter == null || !filter.hasAction(Intent.ACTION_VIEW)
                || !filter.hasCategory(Intent.CATEGORY_BROWSABLE)
                || !filter.hasCategory(Intent.CATEGORY_DEFAULT)
                || !filter.hasDataScheme("https") || filter.countDataAuthorities() != 0
                || filter.countDataSchemeSpecificParts() != 0 || filter.countDataPaths() != 0) return null;
        return view(url).setClassName(result.activityInfo.packageName, result.activityInfo.name);
    }
}
