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
        check(group.select(List.of(1,2), all));
        check(group.label(1, NexusGroup.Alias.DUDU, all));
        check(group.alias(1) == NexusGroup.Alias.DUDU);
        check(!group.label(3, NexusGroup.Alias.GEMINI, all));
        var owner = group.add(NexusGroup.Role.OWNER, 0, NexusGroup.Kind.TEXT, "Compare these choices", all);
        var copied = group.add(NexusGroup.Role.EXTERNAL, 1, NexusGroup.Kind.TEXT, "An external answer", all);
        var evidence = group.add(NexusGroup.Role.EVIDENCE, 2, NexusGroup.Kind.PUBLIC_LINK, "https://youtu.be/AbC?q=1", all);
        check(owner != null && owner.source() == 0 && owner.role() == NexusGroup.Role.OWNER);
        check(copied != null && copied.alias() == NexusGroup.Alias.DUDU && copied.role() == NexusGroup.Role.EXTERNAL);
        check(evidence != null && evidence.payload().equals("https://youtu.be/AbC"));
        check(group.add(NexusGroup.Role.EXTERNAL, 3, NexusGroup.Kind.TEXT, "not selected", all) == null);
        check(group.add(NexusGroup.Role.OWNER, 1, NexusGroup.Kind.TEXT, "forged owner", all) == null);
        check(group.add(NexusGroup.Role.EVIDENCE, 2, NexusGroup.Kind.TEXT, "password=secret", all) == null);
        var forward = group.forward(copied.id(), 2, all);
        check(forward != null && forward.payload().equals(copied.payload()));
        check(group.forward(copied.id(), 3, all) == null);
        check(!group.hasIntent(1, "owner/repo", NexusGroup.Scope.AUDIT_READ, all));
        check(group.setIntent(1, "owner/repo", NexusGroup.Scope.AUDIT_READ, true, all));
        check(group.hasIntent(1, "OWNER/REPO", NexusGroup.Scope.AUDIT_READ, all));
        check(!group.hasIntent(1, "owner/repo", NexusGroup.Scope.MERGE, all));
        check(!group.hasIntent(2, "owner/repo", NexusGroup.Scope.AUDIT_READ, all));
        check(!group.hasIntent(1, "owner/other", NexusGroup.Scope.AUDIT_READ, all));
        check(!group.setIntent(1, "owner/../bad", NexusGroup.Scope.MERGE, true, all));
        check(group.replaceIntents(1, "owner/repo", List.of(NexusGroup.Scope.PROPOSE, NexusGroup.Scope.BRANCH_PR), all));
        check(!group.hasIntent(1, "owner/repo", NexusGroup.Scope.AUDIT_READ, all));
        check(group.hasIntent(1, "owner/repo", NexusGroup.Scope.PROPOSE, all));
        check(!group.hasIntent(1, "owner/repo", NexusGroup.Scope.MERGE, all));
        group.revokeIntent(1, "owner/repo", all);
        check(!group.hasIntent(1, "owner/repo", NexusGroup.Scope.PROPOSE, all));
        check(!group.hasIntent(1, "owner/repo", NexusGroup.Scope.AUDIT_READ, all));
        check(group.setIntent(2, "owner/repo", NexusGroup.Scope.PROPOSE, true, all));
        group.forget(2);
        check(!group.stillCurrent(forward, all));
        check(!group.hasIntent(2, "owner/repo", NexusGroup.Scope.PROPOSE, all));
        check(group.select(List.of(2), all));
        check(!group.hasIntent(2, "owner/repo", NexusGroup.Scope.PROPOSE, all));
        for (int i = group.messages().size(); i < 20; i++) check(group.add(NexusGroup.Role.OWNER, 0, NexusGroup.Kind.TEXT, "manual", all) != null);
        check(group.add(NexusGroup.Role.OWNER, 0, NexusGroup.Kind.TEXT, "overflow", all) == null);
        group.clearMessages();
        check(group.messages().isEmpty());
        check(group.forward(copied.id(), 2, all) == null);
        group.clear();
        check(group.participants(all).isEmpty() && group.messages().isEmpty());
        check(!NexusCapturePolicy.allow(false, true, NexusCapturePolicy.Surface.REDACTED_GROUP));
        check(NexusCapturePolicy.allow(true, true, NexusCapturePolicy.Surface.REDACTED_GROUP));
        check(!NexusCapturePolicy.allow(true, false, NexusCapturePolicy.Surface.REDACTED_GROUP));
        check(NexusCapturePolicy.allow(true, true, NexusCapturePolicy.Surface.GROUP_SETUP));
        check(NexusCapturePolicy.allow(true, true, NexusCapturePolicy.Surface.WORKSPACE));
        for (var surface : NexusCapturePolicy.Surface.values()) {
            check(!NexusCapturePolicy.allow(false, true, surface));
            check(!NexusCapturePolicy.allow(true, false, surface));
            if (surface != NexusCapturePolicy.Surface.REDACTED_GROUP && surface != NexusCapturePolicy.Surface.GROUP_SETUP
                    && surface != NexusCapturePolicy.Surface.WORKSPACE) check(!NexusCapturePolicy.allow(true, true, surface));
        }
        check(group.select(List.of(1,2), all));
        check(group.label(1, NexusGroup.Alias.CHATGPT, all));
        check(group.alias(1) == NexusGroup.Alias.CHATGPT && group.alias(1) != NexusGroup.Alias.DUDU);
        check(group.labelCustom(1, "Dudù locale", all));
        check(group.customLabel(1).equals("Dudù locale") && group.alias(1) == NexusGroup.Alias.NONE);
        check(!group.labelCustom(1, "https://private.example", all));
        check(!group.labelCustom(1, "name\nline", all));
        check(!group.labelCustom(1, "ghp_abcdefghijklmnopqrstuvwxyz", all));
        check(!group.labelCustom(1, "x".repeat(33), all));
        check(!group.labelCustom(3, "Outside", all));

        // A bad local name must not hide/split the participant label or change consent.
        var labelPreview = group.preview(2, NexusGroup.Kind.TEXT, "synthetic", all);
        for (String invalidLabel : List.of(
                String.valueOf((char) 0x00a0), String.valueOf((char) 0x3000),
                String.valueOf((char) 0x202f), " " + (char) 0x00a0 + (char) 0x3000 + " ",
                "Dudù" + (char) 0x2028 + "Gemini", "Dudù" + (char) 0x2029 + "Gemini",
                "\nDudù", "Dudù\r", (char) 0 + "Dudù", "Dudù" + (char) 0x200f)) {
            check(!group.labelCustom(1, invalidLabel, all));
            check(group.customLabel(1).equals("Dudù locale"));
            check(group.stillCurrent(labelPreview, all));
        }
        check(group.labelCustom(1, "  Dudù locale  ", all));
        check(group.customLabel(1).equals("Dudù locale"));
        String unicodeName = "Dudù" + (char) 0x00a0 + "locale 日本語";
        check(group.labelCustom(1, unicodeName, all));
        check(group.customLabel(1).equals(unicodeName));
        check(!group.stillCurrent(labelPreview, all)); // valid rename still invalidates consent
        check(group.labelCustom(1, "Dudù locale", all));
        var customMessage = group.add(NexusGroup.Role.EXTERNAL, 1, NexusGroup.Kind.TEXT, "Selected by owner", all);
        check(customMessage != null && customMessage.customLabel().equals("Dudù locale"));
        check(group.labelCustom(1, "Gemini personale", all));
        check(customMessage.customLabel().equals("Dudù locale"));
        check(group.label(1, NexusGroup.Alias.CHATGPT, all) && group.customLabel(1).isEmpty());
        check(group.labelCustom(1, "Name", all));
        group.forget(1);
        check(group.customLabel(1).isEmpty() && !group.labelCustom(1, "Other", all));
        group.clear();
        check(group.messageCount() == 0);
        System.out.println("PASS: " + checks + " Nexus local membership, privacy and preview checks");
    }
}
