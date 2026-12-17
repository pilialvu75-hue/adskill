package dev.aivexus.adskill;

import static org.junit.Assert.*;
import org.junit.Test;

public final class CleanCopyLinkTest {
    private static final String ORIGIN = "example.test:443";

    @Test public void removesOnlyKnownAttributionFields() {
        String raw = "https://example.test/a%2Fb?utm_source=mail&q=a+b%20c&gclid=123&q=alt"
            + "&source=important&uTm_MeDiUm=cpc&not_utm_source=keep&g%63lid=456#exact%2Fanchor";
        assertEquals("https://example.test/a%2Fb?q=a+b%20c&q=alt&source=important"
            + "&not_utm_source=keep#exact%2Fanchor", CleanCopyLink.forVisiblePage(raw, ORIGIN));
        assertEquals("https://example.test/#a", CleanCopyLink.forVisiblePage(
            "https://example.test/?utm_campaign=x&fbclid=1#a", ORIGIN));
        var exact = "https://example.test/%2F?q=x%2fy&si=unchanged#z?test=1";
        assertSame(exact, CleanCopyLink.forVisiblePage(exact, ORIGIN));
        assertEquals("https://example.test/path?m=%26utm_source%3Dx&&q=keep&",
            CleanCopyLink.forVisiblePage("https://example.test/path?m=%26utm_source%3Dx"
                + "&&utm_content=drop&q=keep&", ORIGIN));
    }

    @Test public void removesYouTubeShareMarkerOnlyFromExactPublicVideoLinks() {
        for (String page : new String[] {
            "https://www.youtube.com/watch?v=dQw4w9WgXcQ&",
            "https://m.youtube.com/shorts/dQw4w9WgXcQ?",
            "https://youtube.com/live/dQw4w9WgXcQ?",
            "https://youtu.be/dQw4w9WgXcQ?"
        }) {
            var origin = BrowserGuard.origin(BrowserGuard.https(page + "si=one"));
            var raw = page + "s%69=one&t=43s&list=a%2Bb&si=two#chapter";
            assertEquals(page + "t=43s&list=a%2Bb#chapter", CleanCopyLink.forVisiblePage(raw, origin));
            assertNull(CleanCopyLink.forVisiblePage(page + "si=one&token=secret", origin));
        }
        for (String raw : new String[] {
            "https://www.youtube.com/channel/test?si=keep",
            "https://www.youtube.com/watch?v=wrong&si=keep",
            "https://youtube.com.example.org/watch?v=dQw4w9WgXcQ&si=keep",
            "https://youtu.be/redirect?si=keep",
            "https://youtube.com:444/shorts/dQw4w9WgXcQ?si=keep",
            "https://www.youtube.com/watch?v=dQw4w9WgXcQ#si=keep"
        }) {
            var origin = BrowserGuard.origin(BrowserGuard.https(raw));
            assertEquals(raw, CleanCopyLink.forVisiblePage(raw, origin));
        }
    }

    @Test public void doesNotCopyLikelySensitiveOrSignedUrls() {
        for (String suffix : new String[] {
            "?code=abc&state=x&utm_source=y", "?%74oken=secret", "?X-Amz-Signature=signed",
            "?X-Goog-Signature=signed", "?q=a;signature=c", "#/callback?access_token=abc",
            "#token=abc", "?CF_Authorization=abc", "?password=abc"
        }) assertNull(suffix, CleanCopyLink.forVisiblePage("https://example.test/" + suffix, ORIGIN));
    }

    @Test public void requiresTheApprovedHttpsOrigin() {
        for (String raw : new String[] {null, "", "http://example.test/", "https://user@example.test/",
                "https://example.test.evil/", "https://example.test:444/", "https://example.test/%x"}) {
            assertNull(raw, CleanCopyLink.forVisiblePage(raw, ORIGIN));
        }
        assertNull(CleanCopyLink.forVisiblePage("https://example.test/", null));
        assertNull(CleanCopyLink.forVisiblePage("https://example.test/" + "x".repeat(2050), ORIGIN));
    }
}
