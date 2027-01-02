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
        auditContract();
        auditUiContract();
        System.out.println("PASS: " + checks + " Nexus local membership, privacy, preview and manual audit checks");
    }
    private static void auditContract() {
        var group = new NexusGroup();
        var live = List.of(1,2,3);
        String repo = "Owner/Repo", commit = "0123456789ABCDEF0123456789ABCDEF01234567";
        String brief = "Audit à deux\nsource: 🧪";
        check(group.select(live, live));
        check(group.labelCustom(1, "Reviewer", live));
        check(group.labelCustom(2, "Reviewer", live)); // same name must not alias identities
        check(group.startAudit(repo, commit, brief, 1, 2, live) == null);
        check(group.setIntent(1, repo, NexusGroup.Scope.AUDIT_READ, true, live));
        check(group.setIntent(2, repo, NexusGroup.Scope.PROPOSE, true, live));
        check(group.startAudit(repo, commit, brief, 1, 2, live) == null);
        check(group.setIntent(2, repo, NexusGroup.Scope.AUDIT_READ, true, live));
        check(group.startAudit(repo, commit, brief, 1, 1, live) == null);
        check(group.startAudit(repo, commit, brief, 1, 3, live) == null);
        check(group.startAudit("Owner/Other", commit, brief, 1, 2, live) == null);
        check(group.startAudit(repo, "main", brief, 1, 2, live) == null);
        check(group.startAudit(repo, commit, "x".repeat(2001), 1, 2, live) == null);
        check(group.startAudit(repo, commit, "token=abc", 1, 2, live) == null);
        check(group.startAudit(repo, commit, " " + (char)0x00a0, 1, 2, live) == null);
        check(group.startAudit(repo, commit, String.valueOf((char)0xd800), 1, 2, live) == null);
        var packet = group.startAudit(repo, commit, brief, 1, 2, live);
        check(packet != null && packet.repository().equals("owner/repo"));
        check(packet.commit().equals(commit.toLowerCase(java.util.Locale.ROOT)));
        check(packet.brief().equals(brief));
        // Independent Python hashlib/struct fixture; same digest algorithm for future Windows parity.
        check(packet.sha256().equals("fc080ff4acaa7b892fdede12e075d6ce21fe34ac57b99212c429293a40289160"));
        long id = packet.id(); String hash = packet.sha256();
        check(group.prepareAuditBrief(id, hash, 3, live) == null);
        check(group.prepareAuditBrief(id, "bad", 1, live) == null);
        check(!group.auditBriefCurrent(id, hash, 1, live));
        check(!group.importAuditReview(id, hash, 1, "Early", live));
        var a = group.prepareAuditBrief(id, hash, 1, live);
        var b = group.prepareAuditBrief(id, hash, 2, live);
        check(a != null && a.equals(b) && a.equals(packet));
        check(group.auditBriefCurrent(id, hash, 1, live));
        check(group.auditBriefCurrent(id, hash, 2, live));
        check(!group.auditBriefCurrent(id, hash, 3, live));
        check(!group.importAuditReview(id, "wrong", 1, "Bad hash", live));
        check(!group.importAuditReview(id, hash, 3, "Not a reviewer", live));
        // Preparation is only a preview, never a successful local copy receipt.
        check(!group.importAuditReview(id, hash, 1, "Prepared only", live));
        check(group.recordAuditCopy(id, hash, 1, live));
        check(group.recordAuditCopy(id, hash, 2, live));
        check(!group.importAuditReview(id, hash, 1, "password=secret", live));
        check(!group.importAuditReview(id, hash, 1, "x".repeat(2001), live));
        check(group.importAuditReview(id, hash, 2, "B disagrees", live)); // reverse arrival order
        check(group.auditPair(id, hash, live) == null);
        check(group.reconcileAudit(id, hash, "agree", "dissent", live) == null);
        check(!group.importAuditReview(id, hash, 2, "Overwrite B", live));
        check(group.importAuditReview(id, hash, 1, "A agrees", live));
        var pair = group.auditPair(id, hash, live);
        check(pair.reviewerA().member().serial() == 1 && pair.reviewerB().member().serial() == 2);
        check(pair.reviewerA().member().customLabel().equals(pair.reviewerB().member().customLabel()));
        check(pair.reviewerA().ownerImportedText().equals("A agrees"));
        check(pair.reviewerB().ownerImportedText().equals("B disagrees"));
        check(group.reconcileAudit(id, hash, "same evidence", "opposite findings", live).pair().equals(pair));
        check(group.reconcileAudit(id, hash, "same evidence", "token=abc", live) == null);
        check(group.messages().isEmpty()); // no leaking a hidden review to the ordinary timeline
        check(!group.hasIntent(1, repo, NexusGroup.Scope.PROPOSE, live));
        check(!group.hasIntent(1, repo, NexusGroup.Scope.BRANCH_PR, live));
        check(!group.hasIntent(1, repo, NexusGroup.Scope.MERGE, live));
        group.revokeIntent(2, repo, live);
        check(!group.auditBriefCurrent(id, hash, 1, live));
        check(group.auditPair(id, hash, live) == null);
        check(group.setIntent(2, repo, NexusGroup.Scope.AUDIT_READ, true, live));
        check(group.auditPair(id, hash, live) == null); // revoke then regrant doesn't resurrect
        var restart = group.startAudit(repo, commit, brief, 1, 2, live);
        check(restart.id() != id && restart.sha256().equals(hash));
        check(!group.importAuditReview(id, hash, 1, "Late previous reply", live));
        check(group.prepareAuditBrief(restart.id(), hash, 1, live) != null);
        check(group.labelCustom(1, "New name", live));
        check(!group.auditBriefCurrent(restart.id(), hash, 1, live));
        check(!group.importAuditReview(restart.id(), hash, 1, "Late reply", live));
        var renamed = group.startAudit(repo, commit, brief, 1, 2, live);
        group.clearMessages();
        check(group.prepareAuditBrief(renamed.id(), hash, 1, live) == null);
        var cleared = group.startAudit(repo, commit, brief, 1, 2, live);
        check(group.prepareAuditBrief(cleared.id(), hash, 1, live) != null);
        check(!group.auditBriefCurrent(cleared.id(), hash, 1, List.of(1,3)));
        check(group.select(live, live));
        check(group.setIntent(2, repo, NexusGroup.Scope.AUDIT_READ, true, live));
        var rejoined = group.startAudit(repo, commit, brief, 1, 2, live);
        check(group.prepareAuditBrief(rejoined.id(), hash, 1, live) != null);
        check(group.replaceIntents(2, repo, List.of(NexusGroup.Scope.PROPOSE), live));
        check(!group.auditBriefCurrent(rejoined.id(), hash, 1, live));
        check(group.setIntent(2, repo, NexusGroup.Scope.AUDIT_READ, true, live));
        var cancelled = group.startAudit(repo, commit, brief, 1, 2, live);
        group.cancelAudit();
        check(group.prepareAuditBrief(cancelled.id(), hash, 1, live) == null);
        var finalPacket = group.startAudit(repo, commit, brief + "!", 1, 2, live);
        check(!finalPacket.sha256().equals(hash));
        group.clear();
        check(group.prepareAuditBrief(finalPacket.id(), finalPacket.sha256(), 1, live) == null);
    }

    // The native dialog uses these receipt-bound entry points instead of
    // treating a prepared (possibly cancelled) preview as copied/sent.
    private static void auditUiContract() {
        var group = new NexusGroup();
        var live = List.of(1,2,3);
        String repo = "owner/repo", commit = "0123456789abcdef0123456789abcdef01234567";
        check(group.select(live, live));
        check(group.setIntent(1, repo, NexusGroup.Scope.AUDIT_READ, true, live));
        check(group.setIntent(2, repo, NexusGroup.Scope.AUDIT_READ, true, live));
        var packet = group.startAudit(repo, commit, "owner brief", 1,2,live);
        check(packet != null);
        long id = packet.id(); String digest = packet.sha256();
        var state = group.auditProgress(live);
        check(state.a().serial() == 1 && state.b().serial() == 2);
        check(!state.copiedA() && !state.copiedB() && !state.reviewedA() && !state.reviewedB());
        check(!group.recordAuditCopy(id, digest, 1, live)); // no preview
        check(!group.importCopiedAuditReview(id, digest, 1, "review A", live));
        check(group.prepareAuditBrief(id, digest, 1, live) == packet);
        check(!group.importCopiedAuditReview(id, digest, 1, "review A", live)); // cancelled preview
        check(!group.recordAuditCopy(id, digest, 3, live));
        check(!group.recordAuditCopy(id + 1, digest, 1, live));
        check(!group.recordAuditCopy(id, digest + "x", 1, live));
        check(group.auditBriefCurrent(id, digest, 1, live));
        check(group.recordAuditCopy(id, digest, 1, live));
        // Re-copy remains possible before an answer is accepted.
        check(group.prepareAuditBrief(id, digest, 1, live) == packet);
        check(group.auditBriefCurrent(id, digest, 1, live));
        check(group.recordAuditCopy(id, digest, 1, live));
        check(group.auditProgress(live).copiedA() && !group.auditProgress(live).copiedB());
        check(group.importCopiedAuditReview(id, digest, 1, "review A", live));
        check(!group.importCopiedAuditReview(id, digest, 1, "duplicate", live));
        // A stale captured preview must not remain copy-authorized for that slot.
        check(group.prepareAuditBrief(id, digest, 1, live) == null);
        check(!group.auditBriefCurrent(id, digest, 1, live));
        check(!group.recordAuditCopy(id, digest, 1, live));
        check(group.auditPair(id, digest, live) == null);
        check(group.prepareAuditBrief(id, digest, 2, live) == packet);
        check(!group.importCopiedAuditReview(id, digest, 2, "review B", live));
        check(group.recordAuditCopy(id, digest, 2, live));
        check(!group.importCopiedAuditReview(id, digest, 2, "token=abc", live));
        check(group.importCopiedAuditReview(id, digest, 2, "review B", live));
        var pair = group.auditPair(id, digest, live);
        check(pair.reviewerA().member().serial() == 1 && pair.reviewerA().ownerImportedText().equals("review A"));
        check(pair.reviewerB().member().serial() == 2 && pair.reviewerB().ownerImportedText().equals("review B"));
        check(group.auditProgress(live).reviewedA() && group.auditProgress(live).reviewedB());
        // Ambiguous browser serials and loss/regrant of the scope revoke the
        // old packet, even if the labels and repo happen to match again.
        check(group.auditProgress(List.of(1,1,2,3)) == null);
        check(!group.recordAuditCopy(id, digest, 1, live));
        check(group.startAudit(repo, commit, "brief", 1,2,List.of(1,2,2)) == null);
        var next = group.startAudit(repo, commit, "brief", 1,2,live);
        check(next != null);
        check(group.prepareAuditBrief(next.id(), next.sha256(), 1, live) == next);
        check(group.recordAuditCopy(next.id(), next.sha256(), 1, live));
        check(group.setIntent(1, repo, NexusGroup.Scope.AUDIT_READ, false, live));
        check(group.setIntent(1, repo, NexusGroup.Scope.AUDIT_READ, true, live));
        check(!group.importCopiedAuditReview(next.id(), next.sha256(), 1, "review", live));
        check(group.auditProgress(live) == null);
        var renamed = group.startAudit(repo, commit, "brief", 1,2,live);
        check(group.prepareAuditBrief(renamed.id(), renamed.sha256(), 1, live) != null);
        check(group.recordAuditCopy(renamed.id(), renamed.sha256(), 1, live));
        check(group.labelCustom(1, "New name", live));
        check(!group.importCopiedAuditReview(renamed.id(), renamed.sha256(), 1, "review", live));
        check(group.auditProgress(live) == null);
        check(group.startAudit(repo, commit, "brief", 1,2,List.of(0,1,2)) == null);
    }

}
