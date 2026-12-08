package dev.aivexus.adskill;

import java.net.URI;
import java.util.List;

public final class BrowserBookmarksTest {
    private static final String CHAPTER = "https://example.com:8443/reader/ch%201?ref=a%2Bb&lang=it#page-5";
    private static final String OTHER = "https://example.org/other";

    public static void main(String[] args) {
        BrowserBookmarks bookmarks = new BrowserBookmarks(null);
        check(bookmarks.links().isEmpty(), "empty list");
        check(bookmarks.save("  " + CHAPTER + " \n") == BrowserBookmarks.SaveResult.SAVED, "save copied text");
        check(bookmarks.save(OTHER) == BrowserBookmarks.SaveResult.SAVED, "save second link");
        check(bookmarks.save(CHAPTER) == BrowserBookmarks.SaveResult.DUPLICATE, "no duplicate");
        BrowserBookmarks restored = new BrowserBookmarks(bookmarks.serialize());
        check(restored.links().equals(List.of(OTHER, CHAPTER)), "restore complete URLs in order");
        check(restored.remove(OTHER), "remove");
        check(!restored.remove(OTHER), "already removed");
        check(new BrowserBookmarks(restored.serialize()).links().equals(List.of(CHAPTER)), "restore after removal");

        for (String invalid : List.of("", "example.com", "http://example.com", "file:///test",
                "content://example.com/test", "https://user@example.com", "https://example.com:0",
                "https://example.com.\u002f", "Copiato: " + CHAPTER, CHAPTER + "\n" + OTHER,
                "https://example.com/" + "a".repeat(16_384))) {
            check(restored.save(invalid) == BrowserBookmarks.SaveResult.INVALID, "invalid copied text");
        }
        check(new BrowserBookmarks("file:///test\n" + CHAPTER + "\n" + CHAPTER + "\n" + OTHER)
            .links().equals(List.of(CHAPTER, OTHER)), "ignore invalid and duplicate stored records");

        URI target = BrowserGuard.https(restored.links().get(0));
        check(!BrowserGuard.allowNavigation(null, target), "saved link does not grant permission");
        check(!BrowserGuard.allowNavigation(BrowserGuard.origin(target), BrowserGuard.https(OTHER)),
            "opening bookmark does not authorize unrelated origin");

        BrowserBookmarks full = new BrowserBookmarks("");
        for (int i = 0; i < BrowserBookmarks.LIMIT; i++) {
            check(full.save("https://example.com/" + i) == BrowserBookmarks.SaveResult.SAVED, "fill list");
        }
        String before = full.serialize();
        check(full.save(CHAPTER) == BrowserBookmarks.SaveResult.FULL, "no silent eviction");
        check(full.save("https://example.com/0") == BrowserBookmarks.SaveResult.DUPLICATE, "duplicate when full");
        check(full.serialize().equals(before), "full collection unchanged");
        check(new BrowserBookmarks(before + "\n" + CHAPTER).links().size() == BrowserBookmarks.LIMIT,
            "cap enforced on load");
        check(full.remove("https://example.com/0"), "free a slot");
        check(full.save(CHAPTER) == BrowserBookmarks.SaveResult.SAVED, "reuse slot");

        System.out.println("BrowserBookmarksTest passed");
    }

    private static void check(boolean condition, String detail) {
        if (!condition) throw new AssertionError(detail);
    }
}
