package dev.aivexus.adskill;

import static org.junit.Assert.*;
import org.junit.Test;

public final class TorHandoffTest {
    @Test public void stripsOnlyQueryAndFragment() {
        assertEquals("https://example.test/a%2Fb", TorHandoff.target(
                "https://example.test/a%2Fb?token=1#data", "example.test:443"));
        assertEquals("https://example.test:8443/path", TorHandoff.target(
                "https://example.test:8443/path", "example.test:8443"));
    }

    @Test public void explicitlyTypedAddressIsNotConvertedToSearchOrInsecureUrl() {
        assertEquals("https://example.test/a%2Fb", TorHandoff.newAddress(" https://example.test/a%2Fb?q=abc#two "));
        assertNull(TorHandoff.newAddress("example.test"));
        assertNull(TorHandoff.newAddress("a private search"));
        assertNull(TorHandoff.newAddress("http://example.test/"));
        assertNull(TorHandoff.newAddress("https://user:password@example.test/"));
        assertNull(TorHandoff.newAddress("https://duckduckgo.com/?q=typed"));
        assertNull(TorHandoff.newAddress("https://example.test/" + "a".repeat(2050)));
    }

    @Test public void ordinaryBrowserRejectsOnionAddressesWithoutSearching() {
        for (String host : new String[] {"hidden.onion", "SUB.Hidden.ONION", "hidden.onion.", "onion"}) {
            assertTrue(BrowserGuard.isOnionHost(host));
            assertNull(BrowserGuard.https("https://" + host + "/path"));
            assertNull(BrowserAddress.resolve("https://" + host + "/path"));
        }
        assertNull(BrowserAddress.resolve("hidden.onion"));
        assertFalse(BrowserGuard.isOnionHost("onion.example"));
        assertFalse(BrowserGuard.isOnionHost("myonion"));
        assertNotNull(BrowserGuard.https("https://onion.example/"));
    }

    @Test public void requiresApprovedHttpsAndNeverSharesSearch() {
        assertNull(TorHandoff.target(null, "example.test:443"));
        assertNull(TorHandoff.target("http://example.test", "example.test:443"));
        assertNull(TorHandoff.target("javascript:alert(1)", "example.test:443"));
        assertNull(TorHandoff.target("https://name:password@example.test/", "example.test:443"));
        assertNull(TorHandoff.target("https://foreign.test/?secret", "example.test:443"));
        assertNull(TorHandoff.target("https://example.test:8443/", "example.test:443"));
        assertNull(TorHandoff.target("https://duckduckgo.com/?q=typed", "duckduckgo.com:443"));
    }
}
