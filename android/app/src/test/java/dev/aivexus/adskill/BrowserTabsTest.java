package dev.aivexus.adskill;

import static org.junit.Assert.*;
import java.net.URI;
import java.util.concurrent.atomic.AtomicInteger;
import org.junit.Test;

public final class BrowserTabsTest {
    @Test public void cappedTabsDoNotEvenConstructNinthView() {
        BrowserTabs<Object> tabs = new BrowserTabs<>();
        AtomicInteger created = new AtomicInteger();
        Object first = null;
        for (int i = 0; i < BrowserTabs.LIMIT; i++) {
            Object added = tabs.add(() -> {
                created.incrementAndGet();
                return new Object();
            });
            assertSame(added, tabs.active());
            if (i == 0) first = added;
        }
        assertNull(tabs.add(() -> {
            fail("must not construct a ninth view");
            return new Object();
        }));
        assertEquals(8, created.get());
        assertTrue(tabs.select(first));
        assertSame(first, tabs.removeActive());
        assertFalse(tabs.select(first));
        assertNotNull(tabs.active());
        while (tabs.removeActive() != null) {}
        assertNull(tabs.active());
        assertTrue(tabs.canAdd());
    }

    @Test public void tabOriginsAndExplicitApprovalsStaySeparate() {
        BrowserTabGuard a = new BrowserTabGuard();
        BrowserTabGuard b = new BrowserTabGuard();
        URI first = BrowserGuard.https("https://first.example/");
        URI second = BrowserGuard.https("https://second.example/");
        assertTrue(a.authorize(first));
        assertTrue(b.authorize(second));
        assertTrue(a.allows(first));
        assertFalse(a.allows(second));
        assertFalse(b.allows(first));
        assertTrue(b.allows(second));
        assertTrue(a.blocks(second, true));
        assertFalse(a.blocks(first, true));
        a.blocked(second, true);
        b.blocked(first, false); // background/redirect: no user-approvable request
        assertSame(second, a.pending());
        assertNull(b.pending());
        assertSame(second, a.takePending());
        assertNull(a.takePending());
        assertFalse(a.allows(second)); // taking the offer is not an implicit authorization
        a.blocked(second, true);
        a.clearPending(); // switch away
        assertNull(a.pending());
        assertFalse(a.authorize(URI.create("http://first.example/")));
        assertTrue(a.allows(first));
        a.close();
        a.blocked(second, true);
        assertNull(a.pending());
        assertTrue(a.blocks(first, true));
        assertTrue(a.blocks(first, false));
        assertFalse(a.authorize(first));
        assertTrue(b.allows(second));
    }
}
