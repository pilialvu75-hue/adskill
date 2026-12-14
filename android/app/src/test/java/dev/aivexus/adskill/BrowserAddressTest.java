package dev.aivexus.adskill;

import org.junit.Test;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertNull;

public class BrowserAddressTest {
    @Test public void acceptsHttpsAndBareHosts() {
        assertEquals("https://example.org/a?x=1", BrowserAddress.resolve("  https://example.org/a?x=1  ").toString());
        assertEquals("https://example.org:8443/path", BrowserAddress.resolve("example.org:8443/path").toString());
    }

    @Test public void escapesSearchTerms() {
        assertEquals("https://duckduckgo.com/?q=caff%C3%A8+%26+libri", BrowserAddress.resolve("caffè & libri").toString());
    }

    @Test public void historyOmitsTokensSearchTermsAndBlockedOrigins() {
        assertEquals("https://example.org/callback",
            BrowserAddress.historyUrl("https://example.org/callback?code=secret#token", "example.org:443"));
        assertNull(BrowserAddress.historyUrl("https://elsewhere.org/a?token=secret", "example.org:443"));
        assertNull(BrowserAddress.historyUrl("https://duckduckgo.com/?q=test", "duckduckgo.com:443"));
        assertNull(BrowserAddress.historyUrl("http://example.org", "example.org:443"));
    }

    @Test public void invalidAddressesNeverBecomeSearches() {
        for (String text : new String[] {"", "http://example.org", "javascript:alert(1)",
                "https://name:password@example.org/", "//example.org", "example.org:0", "bad..example"}) {
            assertNull(text, BrowserAddress.resolve(text));
        }
    }
}
