package dev.aivexus.adskill;

import org.junit.Test;
import static org.junit.Assert.*;
import static dev.aivexus.adskill.TorPerAppProfiles.*;
import static dev.aivexus.adskill.TorPerAppWarningSession.*;

public final class TorPerAppWarningSessionTest {
    private static final String FR_APP = "test.fixture.one";
    private static final String IT_APP = "test.fixture.two";
    private static final String SELF = "dev.aivexus.adskill.torperapplab";
    private static final Profile FR = new Profile(Mode.TOR_COUNTRY, "FR");
    private static final Profile IT = new Profile(Mode.TOR_COUNTRY, "IT");
    private static final Decision BLOCKED = new Decision(Action.BLOCK, null);

    private final TorPerAppWarningSession session = new TorPerAppWarningSession();

    private Result fail(String app, int uid, Profile profile) {
        return session.evaluate(app, uid, Attribution.EXACT_UID, true, SELF, profile, BLOCKED);
    }

    @Test public void continueRequiresExplicitCurrentAppWarningAndDoesNotChangeOtherApp() {
        var first = fail(FR_APP, 10001, FR);
        assertEquals(Next.AVVISO, first.next());
        assertEquals(Next.BLOCK_UNKNOWN, session.choose(IT_APP, 10002, first.warningToken(), Choice.CONTINUE_WITHOUT_VPN));
        assertEquals(Next.BLOCK_UNKNOWN, session.choose(FR_APP, 10002, first.warningToken(), Choice.CONTINUE_WITHOUT_VPN));
        assertEquals(Next.CONTINUA_SENZA_VPN,
            session.choose(FR_APP, 10001, first.warningToken(), Choice.CONTINUE_WITHOUT_VPN));
        assertEquals(Next.CONTINUA_SENZA_VPN, fail(FR_APP, 10001, FR).next());
        assertEquals(Next.AVVISO, fail(IT_APP, 10002, IT).next());
        assertEquals(Next.UNCHANGED, session.evaluate(IT_APP, 10002, Attribution.EXACT_UID, true, SELF,
            IT, new Decision(Action.TOR_COUNTRY, "IT")).next());
        assertEquals(Next.BLOCK_UNKNOWN, session.choose(FR_APP, 10001, first.warningToken(), Choice.RETRY));
    }

    @Test public void cancelRetryRecoveryAndNewSessionRequireFreshWarning() {
        var first = fail(FR_APP, 10001, FR);
        assertEquals(Next.AVVISO, session.choose(FR_APP, 10001, first.warningToken(), Choice.DISMISS));
        var second = fail(FR_APP, 10001, FR);
        assertNotSame(first.warningToken(), second.warningToken());
        assertEquals(Next.RIPROVA, session.choose(FR_APP, 10001, second.warningToken(), Choice.RETRY));
        var third = fail(FR_APP, 10001, FR);
        assertEquals(Next.AVVISO, third.next());
        session.choose(FR_APP, 10001, third.warningToken(), Choice.CONTINUE_WITHOUT_VPN);
        session.endSession();
        assertEquals(Next.AVVISO, fail(FR_APP, 10001, FR).next());
        var latest = fail(FR_APP, 10001, FR);
        session.choose(FR_APP, 10001, latest.warningToken(), Choice.CONTINUE_WITHOUT_VPN);
        assertEquals(Next.UNCHANGED, session.evaluate(FR_APP, 10001, Attribution.EXACT_UID, true, SELF,
            FR, new Decision(Action.TOR_COUNTRY, "FR")).next());
        assertEquals(Next.AVVISO, fail(FR_APP, 10001, FR).next());
        var newProfile = fail(FR_APP, 10001, IT);
        assertEquals(Next.AVVISO, newProfile.next());
        session.endEpisode(FR_APP);
        assertEquals(Next.BLOCK_UNKNOWN,
            session.choose(FR_APP, 10001, newProfile.warningToken(), Choice.CONTINUE_WITHOUT_VPN));
    }

    @Test public void ambiguousIdentityNeverGetsOrRetainsAnExemption() {
        for (var attribution : new Attribution[]{Attribution.RESOLVER_ONLY,
                 Attribution.INVALID_UID_OR_UNKNOWN, Attribution.SHARED_OR_AMBIGUOUS}) {
            var old = fail(FR_APP, 10001, FR);
            assertEquals(new Result(Next.BLOCK_UNKNOWN, null),
                session.evaluate(FR_APP, 10001, attribution, true, SELF, FR, BLOCKED));
            assertEquals(Next.BLOCK_UNKNOWN,
                session.choose(FR_APP, 10001, old.warningToken(), Choice.CONTINUE_WITHOUT_VPN));
        }
    }
}
