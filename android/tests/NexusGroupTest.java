package dev.aivexus.geckoprobe;

import java.util.List;

public final class NexusGroupTest {
    private static int checks;
    private static void check(boolean ok) {
        checks++;
        if (!ok) throw new AssertionError("Nexus assertion " + checks);
    }
    public static void main(String[] args) {
        var group = new NexusGroup();
        var all = List.of(1,2,3,4);
        check(group.participants(all).isEmpty());
        check(group.preview(1, NexusGroup.Kind.TEXT, "hello", all) == null);
        check(!group.select(List.of(5), all));
        check(group.select(List.of(1,3), all));
        check(group.participants(all).equals(List.of(1,3)));
        check(group.preview(2, NexusGroup.Kind.TEXT, "hello", all) == null);
        var note = group.preview(3, NexusGroup.Kind.TEXT, "Hello\nworld", all);
        check(note != null && note.payload().equals("Hello\nworld") && note.recipient() == 3);
        check(group.stillCurrent(note, all));
        check(group.preview(3, NexusGroup.Kind.TEXT, " ", all) == null);
        check(group.preview(3, NexusGroup.Kind.TEXT, "a".repeat(2001), all) == null);
        check(group.preview(3, NexusGroup.Kind.TEXT, "token=abc", all) == null);
        check(group.preview(3, NexusGroup.Kind.TEXT, "ghp_abc123456789012345", all) == null);
        check(group.preview(3, NexusGroup.Kind.TEXT, "a" + (char) 0 + "b", all) == null);
        var link = group.preview(1, NexusGroup.Kind.PUBLIC_LINK, "https://youtu.be/AbC123?tracking=foo#fragment", all);
        check(link != null && link.payload().equals("https://youtu.be/AbC123"));
        for (String invalid : List.of("file:///tmp/private", "http://www.youtube.com/", "https://user:token@www.youtube.com/",
                "https://localhost/", "https://10.0.0.1/", "https://accounts.google.com/login", "https://aivexus.pages.dev/",
                "https://preview.aivexus.pages.dev/", "https://aivexus-pages.cloudflareaccess.com/", "https://github.com/login",
                "https://www.youtube.com/%2fauth"))
            check(group.preview(1, NexusGroup.Kind.PUBLIC_LINK, invalid, all) == null);
        group.forget(3);
        check(!group.stillCurrent(note, all));
        check(group.participants(all).equals(List.of(1)));
        check(!group.stillCurrent(link, all)); // any changed membership revokes prior preview
        var second = group.preview(1, NexusGroup.Kind.TEXT, "fresh", all);
        check(group.stillCurrent(second, all));
        check(group.participants(List.of(2,4)).isEmpty());
        check(!group.stillCurrent(second, all));
        check(group.select(List.of(2), all));
        group.clear();
        check(group.participants(all).isEmpty());
        System.out.println("PASS: " + checks + " Nexus local membership, privacy and preview checks");
    }
}
