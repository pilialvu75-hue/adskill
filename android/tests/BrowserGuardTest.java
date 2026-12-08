package dev.aivexus.adskill;

public final class BrowserGuardTest {
    private static void check(boolean ok, String reason) {
        if (!ok) throw new AssertionError(reason);
    }
    public static void main(String[] args) {
        var chapter = BrowserGuard.https("https://manhuaplus.com/manga/chapter-530-1/");
        String origin = BrowserGuard.origin(chapter);
        check(BrowserGuard.allowNavigation(origin, chapter), "original chapter");
        check(BrowserGuard.allowNavigation(origin,
              BrowserGuard.https("HTTPS://MANHUAPLUS.COM:443/manga/chapter-530-2/")), "same origin");
        check(!BrowserGuard.allowNavigation(origin,
              BrowserGuard.https("https://manhuaplus.com.other.example/x")), "suffix lookalike");
        check(!BrowserGuard.allowNavigation(origin,
              BrowserGuard.https("https://manhuaplus.com:8443/x")), "different port");
        check(BrowserGuard.https("https://manhuaplus.com@ad.example/") == null, "userinfo");
        for (String url : new String[]{"file:///a", "intent://a", "javascript:1",
                "http://manhuaplus.com/", "https://manhuaplus.com./"})
            check(BrowserGuard.https(url) == null, "disallowed URL " + url);
        check(BrowserGuard.blockResource(origin, BrowserGuard.https("https://ad.example/"), true),
            "cross-origin external page");
        check(BrowserGuard.blockResource(origin,
            BrowserGuard.https("https://ad.doubleclick.net/banner.jpg"), false), "known ad host");
        check(!BrowserGuard.blockResource(origin,
            BrowserGuard.https("https://images.example/images/530.jpg"), false), "comic image CDN");
        check(!BrowserGuard.blockResource(origin, chapter, true), "retain chapter");
        System.out.println("PASS: navigation origins, invalid URLs, ad hosts and image CDN");
    }
}
