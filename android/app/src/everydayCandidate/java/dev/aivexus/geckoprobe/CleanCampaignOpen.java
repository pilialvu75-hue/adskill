package dev.aivexus.geckoprobe;

import java.net.URI;
import java.util.Set;

/** Explicit clean navigation, not Brave/ETP or automatic network blocking. */
final class CleanCampaignOpen {
    private static final Set<String> CAMPAIGN = Set.of("utm_source","utm_medium","utm_campaign",
            "utm_content","utm_term","utm_id","gclid","dclid","fbclid","msclkid");
    static String target(String typed) {
        var input=EverydayAddress.resolve(typed);
        if(input==null || input.search()) return null;
        var uri=URI.create(input.url());
        if (uri.getRawQuery()==null || uri.getRawQuery().isEmpty() || uri.getRawFragment()!=null) return null;
        if ("aivexus.pages.dev".equalsIgnoreCase(uri.getHost())
                || uri.getHost()==null || uri.getHost().endsWith(".cloudflareaccess.com")) return null;
        for(String pair:uri.getRawQuery().split("&",-1)) {
            int equal=pair.indexOf('=');
            if(equal<1 || !CAMPAIGN.contains(pair.substring(0,equal))
                    || pair.indexOf(';')>=0) return null;
        }
        return CleanPublicCopy.sanitize(input.url());
    }
}
