package dev.aivexus.adskill;

import java.util.Arrays;
import java.util.HashMap;
import java.util.HashSet;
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

    static Set<String> encodePreview(Map<String, Profile> profiles, Set<String> available, String self) {
        if (profiles == null) throw new IllegalArgumentException("Invalid preference map");
        if (profiles.isEmpty()) return Set.of();
        if (!TorPerAppSelection.valid(profiles.keySet(), available, self))
            throw new IllegalArgumentException("Invalid app selection");
        var entries = new HashSet<String>();
        profiles.forEach((name, profile) -> {
            if (profile == null || profile.mode() == Mode.DIRECT)
                throw new IllegalArgumentException("No direct routing setting in preview");
            entries.add(name + "=" + (profile.mode() == Mode.TOR_AUTO ? "AUTO" : profile.country()));
        });
        return Set.copyOf(entries);
    }

    static Map<String, Profile> decodePreview(Set<String> entries, Set<String> available, String self) {
        if (entries == null || entries.size() > TorPerAppSelection.MAX_PACKAGES)
            throw new IllegalArgumentException("Invalid stored selection");
        var profiles = new HashMap<String, Profile>();
        for (String entry : entries) {
            if (entry == null || entry.length() > 260) throw new IllegalArgumentException("Invalid stored entry");
            int split = entry.indexOf('=');
            if (split <= 0) throw new IllegalArgumentException("Invalid stored entry");
            String name = entry.substring(0, split);
            String preference = entry.substring(split + 1);
            Profile profile = "AUTO".equals(preference)
                ? new Profile(Mode.TOR_AUTO, null) : new Profile(Mode.TOR_COUNTRY, preference);
            if (profiles.putIfAbsent(name, profile) != null)
                throw new IllegalArgumentException("Duplicate stored app");
        }
        encodePreview(profiles, available, self);
        return Map.copyOf(profiles);
    }

    private TorPerAppProfiles() {}
}
