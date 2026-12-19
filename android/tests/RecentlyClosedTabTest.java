package dev.aivexus.geckoprobe;

public class RecentlyClosedTabTest {
    private static void check(boolean value, String test) {
        if (!value) throw new AssertionError(test);
    }

    public static void main(String[] args) {
        var slot = new RecentlyClosedTab();
        // Pure fixtures; nothing opens or transmits these addresses.
        String exact = "https://docs.iana.org/help/article-1";
        slot.remember(exact, true, false, true, 1000);
        check(slot.peek(1001).url().equals(exact), "exact page");
        check(slot.take(1002).mozilla(), "retain ETP, never reopen unprotected");
        check(slot.take(1003) == null, "one-shot");
        for (String invalid : new String[] { null, "", "http://docs.iana.org/action", exact + "?secret=1",
                exact + "#private", "https://x.onion/path", "https://aivexus.pages.dev/app",
                "https://aivexus-pages.cloudflareaccess.com/path", "https://docs.iana.org/login",
                "https://user:pass@docs.iana.org/", "https://docs.iana.org:8443/path",
                "https://docs.iana.org/p%2Fq" }) {
            slot.remember(exact, true, false, false, 2000);
            slot.remember(invalid, true, false, false, 2001);
            check(slot.peek(2002) == null, "reject and remove previous candidate: " + invalid);
        }
        slot.remember(exact, false, false, false, 4000);
        check(slot.take(4001) == null, "unverified page");
        slot.remember(exact, true, true, false, 4000);
        check(slot.take(4001) == null, "managed tab");
        slot.remember(exact, true, false, false, 5000);
        check(slot.peek(64999) != null && slot.take(65000) == null, "expiry");
        slot.remember(exact, true, false, false, 5000);
        slot.clear();
        check(slot.take(5001) == null, "pause invalidation");
        System.out.println("PASS: safe exact URL, no access/Tor/secret/query, one shot and expiry.");
    }
}
