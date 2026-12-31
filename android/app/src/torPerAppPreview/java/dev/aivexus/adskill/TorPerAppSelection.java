package dev.aivexus.adskill;

import java.util.Collection;
import java.util.HashSet;
import java.util.Set;
import java.util.regex.Pattern;

/** Local selector policy; never represents authorization or an active VPN. */
final class TorPerAppSelection {
    private static final Pattern PACKAGE = Pattern.compile("[A-Za-z][A-Za-z0-9_]*(\\.[A-Za-z][A-Za-z0-9_]*)+");
    static final int MAX_PACKAGES = 64;

    static boolean eligible(String name, String self) {
        return name != null && name.length() <= 255 && PACKAGE.matcher(name).matches()
            && !name.equals(self) && !name.equals("dev.aivexus.adskill")
            && !name.startsWith("dev.aivexus.adskill.");
    }

    static boolean valid(Collection<String> requested, Set<String> eligible, String self) {
        if (requested == null || requested.isEmpty() || requested.size() > MAX_PACKAGES) return false;
        var seen = new HashSet<String>();
        for (String name : requested)
            if (!eligible(name, self) || !eligible.contains(name) || !seen.add(name)) return false;
        return true;
    }

    private TorPerAppSelection() {}
}
