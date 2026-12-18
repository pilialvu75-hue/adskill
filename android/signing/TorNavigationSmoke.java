package dev.aivexus.adskill;

import java.util.Objects;

public final class TorNavigationSmoke {
    static void same(Object expected, Object got) {
        if (!Objects.equals(expected, got)) throw new AssertionError(expected + " != " + got);
    }
    public static void main(String[] args) {
        var base = TorReaderClient.target("https://example.test/one/current");
        same("https://example.test/one/next", TorReaderNavigation.address(TorReaderNavigation.link(base, "next")));
        same("https://example.test/new", TorReaderNavigation.address(TorReaderNavigation.link(base, "../new")));
        same(null, TorReaderNavigation.link(base, "javascript:alert(1)"));
        same(null, TorReaderNavigation.link(base, "intent://example.test/"));
        same(null, TorReaderNavigation.link(base, "file:///tmp/test"));
        same(null, TorReaderNavigation.link(base, "data:text/html,test"));
        same(null, TorReaderNavigation.link(base, "http://example.test/"));
        same(null, TorReaderNavigation.link(base, "//user:pass@example.test/"));
        same(null, TorReaderNavigation.link(base, "//127.0.0.1/"));
        same(null, TorReaderNavigation.link(base, "next?key=test"));
        same(null, TorReaderNavigation.link(base, "next#place"));
        same(null, TorReaderNavigation.link(base, "https://short.onion/"));
        String onion = "http://" + "a".repeat(56) + ".onion/";
        same(onion + "next", TorReaderNavigation.address(TorReaderNavigation.link(TorReaderClient.target(onion), "next")));
        same(false, TorReaderNavigation.sameOrigin(base, TorReaderNavigation.link(base, "//other.test/")));
        same(true, TorReaderNavigation.sameOrigin(base, TorReaderNavigation.link(base, "next")));
        var nav = new TorReaderNavigation<Integer>();
        for (int n=0;n<8;n++) nav.visit(n);
        same(7,nav.current());
        for (int n=6;n>=3;n--) same(n,nav.back());
        same(null,nav.back());
        nav.visit(100);
        nav.clear();
        same(null,nav.current()); same(false,nav.canBack());
        System.out.println("PASS: strict in-reader link policy and bounded volatile back navigation");
    }
}
