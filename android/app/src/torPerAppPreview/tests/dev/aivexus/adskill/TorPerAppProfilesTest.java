package dev.aivexus.adskill;

import java.util.Map;
import java.util.Set;
import org.junit.Test;
import static org.junit.Assert.*;
import static dev.aivexus.adskill.TorPerAppProfiles.*;

public final class TorPerAppProfilesTest {
    private static final String SELF = "dev.aivexus.adskill.torperapplab";
    // All packages and exit-country observations are synthetic and no default is saved.
    private final Map<String, Profile> fixture = Map.of(
        "test.fixture.one", new Profile(Mode.TOR_COUNTRY, "FR"),
        "test.fixture.two", new Profile(Mode.TOR_COUNTRY, "IT"),
        "test.fixture.three", new Profile(Mode.TOR_AUTO, null),
        "test.fixture.four", new Profile(Mode.DIRECT, null));

    private Decision decide(String name, Readiness status) {
        return TorPerAppProfiles.decide(fixture, name, Attribution.EXACT_UID, true, SELF, status);
    }

    @Test public void simultaneousProfilesHaveDistinctDecisions() {
        assertEquals(new Decision(Action.TOR_COUNTRY, "FR"), decide("test.fixture.one", new Readiness("test.fixture.one", true, "FR")));
        assertEquals(new Decision(Action.TOR_COUNTRY, "IT"), decide("test.fixture.two", new Readiness("test.fixture.two", true, "IT")));
        assertEquals(Action.TOR_AUTO, decide("test.fixture.three", new Readiness("test.fixture.three", true, null)).action());
        assertEquals(Action.EXPLICIT_DIRECT, decide("test.fixture.four", null).action());
    }

    @Test public void missingWrongOrUnreadyExitNeverBecomesDirect() {
        for (var status : new Readiness[]{null, new Readiness("test.fixture.one", false, "FR"),
                                         new Readiness("test.fixture.one", true, "IT"), new Readiness("test.fixture.one", true, null),
                                         new Readiness("test.fixture.two", true, "FR")})
            assertEquals(Action.BLOCK, decide("test.fixture.one", status).action());
        assertEquals(Action.BLOCK, decide("test.fixture.three", null).action());
        assertEquals(Action.BLOCK, decide("test.fixture.unselected", new Readiness("test.fixture.one", true, "FR")).action());
        assertEquals(Action.BLOCK, TorPerAppProfiles.decide(Map.of(), "test.fixture.one",
            Attribution.EXACT_UID, true, SELF, new Readiness("test.fixture.one", true, "FR")).action());
    }

    @Test public void flowWithoutUniqueCurrentUidNeverRoutes() {
        for (var a : new Attribution[]{Attribution.RESOLVER_ONLY, Attribution.INVALID_UID_OR_UNKNOWN,
            Attribution.SHARED_OR_AMBIGUOUS}) {
            assertEquals(Action.BLOCK, TorPerAppProfiles.decide(fixture, "test.fixture.one", a, true,
                SELF, new Readiness("test.fixture.one", true, "FR")).action());
            assertEquals(Action.BLOCK, TorPerAppProfiles.decide(fixture, "test.fixture.four", a, true,
                SELF, null).action());
        }
        assertEquals(Action.BLOCK, TorPerAppProfiles.decide(fixture, "test.fixture.one",
            Attribution.EXACT_UID, false, SELF, new Readiness("test.fixture.one", true, "FR")).action());
    }

    @Test public void separateCountryPreferencesRoundTripWithAutomaticButNotDirect() {
        var selected = Map.of("test.fixture.one", fixture.get("test.fixture.one"),
            "test.fixture.two", fixture.get("test.fixture.two"),
            "test.fixture.three", fixture.get("test.fixture.three"));
        var available = fixture.keySet();
        var encoded = encodePreview(selected, available, SELF);
        assertEquals(Set.of("test.fixture.one=FR", "test.fixture.two=IT", "test.fixture.three=AUTO"), encoded);
        assertEquals(selected, decodePreview(encoded, available, SELF));
        assertEquals(Map.of(), decodePreview(Set.of(), available, SELF));
        assertThrows(IllegalArgumentException.class, () -> encodePreview(fixture, available, SELF));
    }

    @Test public void invalidOrStalePreferencesAreNotRestoredAsDifferentRoutes() {
        for (var entries : java.util.List.of(Set.of("test.fixture.one=FR", "test.fixture.one=IT"),
                Set.of("test.fixture.one=ZZ"), Set.of("test.fixture.one=DIRECT"),
                Set.of("test.fixture.one=it"), Set.of("test.fixture.one"), Set.of("test.fixture.gone=IT"))) {
            assertThrows(IllegalArgumentException.class, () -> decodePreview(entries, fixture.keySet(), SELF));
        }
    }

    @Test public void countryIsExplicitAndOnlySupportedInCountryMode() {
        assertThrows(IllegalArgumentException.class, () -> new Profile(Mode.TOR_COUNTRY, null));
        assertThrows(IllegalArgumentException.class, () -> new Profile(Mode.TOR_COUNTRY, "ZZ"));
        assertThrows(IllegalArgumentException.class, () -> new Profile(Mode.TOR_COUNTRY, "it"));
        assertThrows(IllegalArgumentException.class, () -> new Profile(Mode.TOR_AUTO, "IT"));
        assertThrows(IllegalArgumentException.class, () -> new Profile(Mode.DIRECT, "FR"));
    }
}
