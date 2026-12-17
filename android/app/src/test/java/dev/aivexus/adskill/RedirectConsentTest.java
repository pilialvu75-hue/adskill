package dev.aivexus.adskill;

import static org.junit.Assert.*;
import java.net.URI;
import org.junit.Test;

public final class RedirectConsentTest {
    private static URI u(String s) { return URI.create(s); }

    @Test public void strictGetAndOneExactOriginPathReturn() {
        URI start = u("https://service.example/area?secret=1");
        URI idp = u("https://signin.example:8443/path?token=2");
        assertTrue(RedirectConsent.eligible(true, true, "GET", idp));
        assertFalse(RedirectConsent.eligible(true, true, "POST", idp));
        assertFalse(RedirectConsent.eligible(false, true, "GET", idp));
        assertFalse(RedirectConsent.eligible(true, false, "GET", idp));
        assertFalse(RedirectConsent.eligible(true, true, "GET", u("https://signin.example:/path")));
        assertFalse(RedirectConsent.eligible(true, true, "GET", u("https://u@signin.example/path")));
        assertFalse(RedirectConsent.eligible(true, true, "GET", u("http://signin.example/path")));
        var flow = new RedirectConsent.Flow(start, 5, 1);
        assertEquals("https://service.example/area", flow.original.toASCIIString());
        assertTrue(flow.returnsTo(u("https://SERVICE.example:443/area?ticket=3"), 5));
        assertFalse(flow.returnsTo(u("https://service.example:444/area"), 5));
        assertFalse(flow.returnsTo(u("https://service.example/area/other"), 5));
        assertFalse(flow.returnsTo(u("https://service.example/area"), 5 + RedirectConsent.FLOW_MS));
        assertTrue(flow.next().canContinue(5));
        assertFalse(flow.next().next().canContinue(5));
    }

    @Test public void approvalExpiresAndCannotBeReusedOnAnotherNavigation() {
        var offer = new RedirectConsent.Offer(u("https://signin.example/"), 100, 4);
        assertTrue(offer.valid(110, 4));
        assertFalse(offer.valid(110, 5));
        assertFalse(offer.valid(100 + RedirectConsent.OFFER_MS, 4));
    }
}
