package dev.aivexus.adskill;

import java.util.Arrays;
import java.util.Locale;
import java.util.Map;
import java.util.Set;

/** Pure lab policy. NOT an Android attribution engine or an egress implementation. */
final class TorPerAppProfiles {
    enum Mode { DIRECT, TOR_AUTO, TOR_COUNTRY }
    enum Action { BLOCK, EXPLICIT_DIRECT, TOR_AUTO, TOR_COUNTRY }
    enum Attribution { EXACT_UID, RESOLVER_ONLY, INVALID_UID_OR_UNKNOWN, SHARED_OR_AMBIGUOUS }

    record Profile(Mode mode, String country) {
        Profile {
            if (mode == null) throw new IllegalArgumentException("mode");
            if (mode == Mode.TOR_COUNTRY) {
                if (country == null || !country.matches("[A-Z]{2}") || !COUNTRIES.contains(country))
                    throw new IllegalArgumentException("Explicit ISO 3166-1 alpha-2 code required");
            } else if (country != null) throw new IllegalArgumentException("This mode has no country");
        }
    }
    /** Assertion from a future trusted verifier scoped to this profile/session, never user input. */
    record Readiness(String ownerPackage, boolean isolatedAndReady, String verifiedExitCountry) {}
    record Decision(Action action, String country) {}

    private static final Set<String> COUNTRIES = Set.copyOf(Arrays.asList(Locale.getISOCountries()));
    private static final Decision BLOCK = new Decision(Action.BLOCK, null);

    static Decision decide(Map<String, Profile> selectedProfiles, String attributedPackage,
                           Attribution attribution, boolean installedInCurrentProfile,
                           String self, Readiness readiness) {
        if (attribution != Attribution.EXACT_UID || !installedInCurrentProfile
            || !TorPerAppSelection.eligible(attributedPackage, self)) return BLOCK;
        var profile = selectedProfiles.get(attributedPackage);
        // Unguarded/unselected normal mode outside a future TUN does not use this function.
        // A packet that reached the routing boundary must not default to direct.
        if (profile == null) return BLOCK;
        if (profile.mode() == Mode.DIRECT) return new Decision(Action.EXPLICIT_DIRECT, null);
        if (readiness == null || !readiness.isolatedAndReady() || !attributedPackage.equals(readiness.ownerPackage())) return BLOCK;
        if (profile.mode() == Mode.TOR_AUTO) return new Decision(Action.TOR_AUTO, null);
        if (!profile.country().equals(readiness.verifiedExitCountry())) return BLOCK;
        return new Decision(Action.TOR_COUNTRY, profile.country());
    }

    private TorPerAppProfiles() {}
}
