package dev.aivexus.geckoprobe;

import java.net.URI;
import org.mozilla.geckoview.ContentBlocking;
import org.mozilla.geckoview.GeckoRuntime;

/** The engine's stock Standard ETP, not the Brave matcher or a custom list. */
final class EverydayMozillaProtection {
    private EverydayMozillaProtection() {}

    static boolean standard(GeckoRuntime runtime) {
        // Read only. Do not mutate the runtime's cookie policy, levels or categories.
        return runtime != null && runtime.getSettings().getContentBlocking()
                .getEnhancedTrackingProtectionCategory() == ContentBlocking.EtpCategory.STANDARD;
    }

    static boolean excluded(String address) {
        try {
            String host = URI.create(address).getHost();
            return "aivexus.pages.dev".equalsIgnoreCase(host)
                    || "aivexus-pages.cloudflareaccess.com".equalsIgnoreCase(host);
        } catch (IllegalArgumentException | NullPointerException unknown) {
            return true;
        }
    }

    static boolean aivexusEntry(String address) {
        var parsed = new HttpsNavigation().parse(address);
        if (parsed == null || !"https://aivexus.pages.dev".equals(parsed.origin())) return false;
        var uri = URI.create(address);
        return uri.getRawQuery() == null && uri.getRawFragment() == null;
    }
}
