package dev.aivexus.adskill;

import java.net.URI;
import java.util.ArrayList;
import java.util.List;

public final class BrowserBookmarksTest {
    private static final String CHAPTER = "https://example.com:8443/reader/ch%201?ref=a%2Bb&lang=it#page-5";
    private static final String OTHER = "https://example.org/other";

    public static void main(String[] args) {
        check(CHAPTER.equals(BrowserBookmarks.validated("  " + CHAPTER + " \n")), "save full URL");
        for (String invalid : List.of("", "example.com", "http://example.com", "file:///test",
                "content://example.com/test", "https://user@example.com", "https://example.com:0",
                "https://example.com./", "Copiato: " + CHAPTER, CHAPTER + "\n" + OTHER,
                "https://example.com/" + "a".repeat(16_384))) {
            check(BrowserBookmarks.validated(invalid) == null, "reject invalid copied data");
        }
        List<String> old = new ArrayList<>();
        old.add(CHAPTER);
        for (int i = 0; i < 80; i++) old.add("https://example.com/" + i);
        String wire = "http://invalid/\n" + String.join("\n", old) + "\n" + CHAPTER;
        check(BrowserBookmarks.legacyNewestFirst(wire).equals(old), "retain every valid legacy row in order");
        check(BrowserBookmarks.legacyNewestFirst(null).isEmpty(), "empty migration");
        URI target = BrowserGuard.https(BrowserBookmarks.validated(CHAPTER));
        check(!BrowserGuard.allowNavigation(null, target), "saved link does not grant permission");
        check(!BrowserGuard.allowNavigation(BrowserGuard.origin(target), BrowserGuard.https(OTHER)),
            "opening bookmark does not authorize unrelated origin");
        System.out.println("BrowserBookmarksTest passed");
    }

    private static void check(boolean condition, String detail) {
        if (!condition) throw new AssertionError(detail);
    }
}
