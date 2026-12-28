package dev.aivexus.adskill;

import java.util.Arrays;
import java.util.Collections;
import java.util.HashSet;
import java.util.Locale;
import java.util.Set;

/**
 * Small, deliberately conservative offline starter list.
 * DNS filtering cannot block in-stream ads or applications using their own DoH.
 */
public final class BlockRules {
    private static final String[] DOMAIN_SUFFIXES = {
        "doubleclick.net",
        "googlesyndication.com",
        "googleadservices.com",
        "adservice.google.com",
        "ads.mopub.com",
        "unityads.unity3d.com",
        "ads.unity3d.com",
        "applovin.com",
        "applvn.com",
        "vungle.com",
        "adcolony.com",
        "chartboost.com",
        "inmobi.com",
        "smaato.net",
        "tapjoy.com",
        "fyber.com",
        "mintegral.com",
        "supersonicads.com",
        "startappservice.com"
    };

    // HashSet of suffixes so lookup stays O(labels) as the list grows
    // (the previous linear endsWith scan was O(list size) per query).
    private static final Set<String> SUFFIX_SET = Collections.unmodifiableSet(
            new HashSet<String>(Arrays.asList(DOMAIN_SUFFIXES)));

    private BlockRules() {}

    /**
     * True iff {@code host} equals a listed suffix or is a subdomain of one
     * (label-boundary match: "notdoubleclick.net" does not match
     * "doubleclick.net"). Behavior is identical to the former linear scan,
     * including null/empty hosts and a trailing dot (not stripped, so
     * "doubleclick.net." does not match, exactly as before).
     */
    public static boolean shouldBlock(String host) {
        if (host == null || host.isEmpty()) return false;
        String name = host.toLowerCase(Locale.ROOT);
        if (SUFFIX_SET.contains(name)) return true;
        int dot = name.indexOf('.');
        while (dot >= 0) {
            if (SUFFIX_SET.contains(name.substring(dot + 1))) return true;
            dot = name.indexOf('.', dot + 1);
        }
        return false;
    }

    public static int count() { return DOMAIN_SUFFIXES.length; }
}
