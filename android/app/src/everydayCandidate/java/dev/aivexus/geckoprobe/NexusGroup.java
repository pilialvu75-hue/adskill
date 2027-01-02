package dev.aivexus.geckoprobe;

import java.util.Collection;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Set;
import java.util.regex.Pattern;

/** Native, in-memory membership only. Participant IDs are browser-local serials, not URLs or account IDs. */
final class NexusGroup {
    enum Kind { TEXT, PUBLIC_LINK }
    enum Role { OWNER, EVIDENCE, EXTERNAL }
    enum Alias { NONE, DUDU, CHATGPT, GEMINI, CLAUDE, GROK, GITHUB, AI_CODER, WHATSAPP, YOUTUBE }
    enum Scope { AUDIT_READ, PROPOSE, BRANCH_PR, MERGE }
    record Message(long id, int source, Alias alias, String customLabel, Role role, Kind kind, String payload) {}
    record IntentPermission(int participant, String repository, Scope scope) {}
    record Preview(int recipient, Kind kind, String payload, long revision) {}
    // Manual-only audit foundation. Labels/response provenance are owner assertions,
    // never authenticated external identities. No transport, persistence or GitHub grant.
    record AuditMember(int serial, Alias alias, String customLabel) {}
    record AuditBrief(long id, String repository, String commit, String brief, String sha256) {}
    record AuditReview(AuditMember member, String ownerImportedText) {}
    record AuditPair(AuditBrief brief, AuditReview reviewerA, AuditReview reviewerB) {}
    record AuditReconciliation(AuditPair pair, String agreement, String dissent) {}
    record AuditProgress(AuditBrief brief, AuditMember a, AuditMember b,
                         boolean copiedA, boolean copiedB, boolean reviewedA, boolean reviewedB) {}
    private static final class Audit {
        final AuditBrief brief;
        final AuditMember a, b;
        final Set<Integer> prepared = new LinkedHashSet<>();
        final Set<Integer> copied = new LinkedHashSet<>();
        final java.util.Map<Integer, AuditReview> reviews = new java.util.HashMap<>();
        Audit(AuditBrief brief, AuditMember a, AuditMember b) {
            this.brief = brief; this.a = a; this.b = b;
        }
    }
    private long auditId;
    private Audit audit;
    private static final int MAX_TABS = 4;
    private static final int MAX_TEXT = 2000;
    private static final Pattern OBVIOUS_SECRET = Pattern.compile(
            "(?is)(?:-----BEGIN [^-]+PRIVATE KEY-----|\\bgh[pousr]_[A-Za-z0-9_]{12,}|\\bgithub_pat_[A-Za-z0-9_]{12,}|\\bsk-[A-Za-z0-9_-]{12,}|(?:authorization|cookie|api[_ -]?key|password|token)\\s*[:=]\\s*[^\\s]+|\\bBearer\\s+[^\\s]+)");
    private final Set<Integer> participants = new LinkedHashSet<>();
    private long revision, messageId;
    private final java.util.Map<Integer, Alias> aliases = new java.util.HashMap<>();
    private final java.util.Map<Integer, String> customLabels = new java.util.HashMap<>();
    private final java.util.List<Message> messages = new java.util.ArrayList<>();
    private final Set<IntentPermission> localIntents = new LinkedHashSet<>();

    List<Integer> participants(Collection<Integer> live) {
        if (participants.retainAll(live)) { revision++; prune(); }
        return java.util.Collections.unmodifiableList(new java.util.ArrayList<>(participants));
    }

    boolean select(Collection<Integer> requested, Collection<Integer> live) {
        var next = new LinkedHashSet<>(requested);
        if (next.size() > MAX_TABS || next.contains(null)
                || next.stream().anyMatch(id -> id <= 0) || !live.containsAll(next)) return false;
        if (!participants.equals(next)) {
            participants.clear();
            participants.addAll(next);
            revision++;
            prune();
        }
        return true;
    }

    void forget(int closed) { if (participants.remove(closed)) { revision++; prune(); } }
    private void prune() {
        audit = null;
        aliases.keySet().retainAll(participants);
        customLabels.keySet().retainAll(participants);
        localIntents.removeIf(p -> !participants.contains(p.participant()));
    }
    void clear() {
        participants.clear();
        aliases.clear();
        customLabels.clear();
        messages.clear();
        localIntents.clear();
        audit = null;
        revision++;
    }
    Alias alias(int participant) { return aliases.getOrDefault(participant, Alias.NONE); }
    boolean label(int participant, Alias alias, Collection<Integer> live) {
        if (alias == null || !participants(live).contains(participant)) return false;
        customLabels.remove(participant);
        if (alias == Alias.NONE) aliases.remove(participant); else aliases.put(participant, alias);
        audit = null;
        revision++;
        return true;
    }
    String customLabel(int participant) { return customLabels.getOrDefault(participant, ""); }
    boolean labelCustom(int participant, String input, Collection<Integer> live) {
        if (!participants(live).contains(participant) || input == null) return false;
        // Validate the original name before trim: edge controls must not be erased
        // and Unicode line/paragraph separators must not split a recipient label.
        if (input.codePoints().anyMatch(c -> {
            int type = Character.getType(c);
            return Character.isISOControl(c) || type == Character.FORMAT
                    || type == Character.LINE_SEPARATOR || type == Character.PARAGRAPH_SEPARATOR;
        })) return false;
        String label = input.trim();
        if (label.isEmpty() || label.length() > 32 || label.codePoints().allMatch(Character::isSpaceChar)
                || label.contains("://") || label.contains("@") || OBVIOUS_SECRET.matcher(label).find()) return false;
        aliases.remove(participant);
        customLabels.put(participant, label);
        audit = null;
        revision++;
        return true;
    }
    int messageCount() { return messages.size(); }
    List<Message> messages() { return java.util.Collections.unmodifiableList(new java.util.ArrayList<>(messages)); }
    void clearMessages() { messages.clear(); audit = null; revision++; }
    Message add(Role role, int source, Kind kind, String manual, Collection<Integer> live) {
        participants(live);
        if (role == null || messages.size() >= 20 || (role == Role.OWNER ? source != 0 : !participants.contains(source))) return null;
        var payload = normalize(kind, manual);
        if (payload == null) return null;
        var message = new Message(++messageId, source, alias(source), customLabel(source), role, kind, payload);
        messages.add(message);
        return message;
    }
    Preview forward(long messageId, int recipient, Collection<Integer> live) {
        if (!participants(live).contains(recipient)) return null;
        for (var message : messages) {
            if (message.id() == messageId) return preview(recipient, message.kind(), message.payload(), live);
        }
        return null;
    }
    // Local planning flags only, intentionally not credentials or executable permissions.
    static boolean repositoryValid(String repository) {
        return repository != null && repository.matches("[A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9][A-Za-z0-9._-]{0,99}")
                && !repository.contains("..");
    }
    boolean setIntent(int member, String repository, Scope scope, boolean enabled, Collection<Integer> live) {
        if (!participants(live).contains(member) || !repositoryValid(repository) || scope == null) return false;
        var p = new IntentPermission(member, repository.toLowerCase(java.util.Locale.ROOT), scope);
        if (enabled) {
            if (localIntents.size() >= 32 && !localIntents.contains(p)) return false;
            if (localIntents.add(p)) audit = null;
        } else if (localIntents.remove(p)) audit = null;
        return true;
    }
    boolean replaceIntents(int member, String repository, Collection<Scope> desired, Collection<Integer> live) {
        if (!participants(live).contains(member) || !repositoryValid(repository) || desired == null
                || desired.stream().anyMatch(scope -> scope == null)) return false;
        String repo = repository.toLowerCase(java.util.Locale.ROOT);
        var next = new LinkedHashSet<>(localIntents);
        next.removeIf(p -> p.participant() == member && p.repository().equals(repo));
        for (Scope scope : desired) next.add(new IntentPermission(member, repo, scope));
        if (next.size() > 32) return false;
        if (!localIntents.equals(next)) audit = null;
        localIntents.clear();
        localIntents.addAll(next);
        return true;
    }
    boolean hasIntent(int member, String repository, Scope scope, Collection<Integer> live) {
        return participants(live).contains(member) && repositoryValid(repository) && scope != null
                && localIntents.contains(new IntentPermission(member, repository.toLowerCase(java.util.Locale.ROOT), scope));
    }
    void revokeIntent(int member, String repository, Collection<Integer> live) {
        if (participants(live).contains(member) && repositoryValid(repository)
                && localIntents.removeIf(p -> p.participant() == member && p.repository().equalsIgnoreCase(repository)))
            audit = null;
    }

    // Freeze *only* user-entered evidence. The same canonical packet goes to A and B.
    // These are local planning permissions; no external access or send is granted.
    AuditBrief startAudit(String repository, String commit, String manualBrief,
                         int reviewerA, int reviewerB, Collection<Integer> live) {
        if (!auditLiveValid(live)) { audit = null; return null; }
        participants(live);
        String brief = auditText(manualBrief);
        if (!repositoryValid(repository) || commit == null || !commit.matches("[0-9a-fA-F]{40}")
                || brief == null || reviewerA == reviewerB
                || !hasIntent(reviewerA, repository, Scope.AUDIT_READ, live)
                || !hasIntent(reviewerB, repository, Scope.AUDIT_READ, live)
                || auditId == Long.MAX_VALUE) return null;
        String repo = repository.toLowerCase(java.util.Locale.ROOT);
        String sha = commit.toLowerCase(java.util.Locale.ROOT);
        var packet = new AuditBrief(++auditId, repo, sha, brief, auditDigest(repo, sha, brief));
        audit = new Audit(packet, auditMember(reviewerA), auditMember(reviewerB));
        return packet;
    }
    private AuditMember auditMember(int serial) {
        return new AuditMember(serial, alias(serial), customLabel(serial));
    }
    // Tab labels are opaque monotonic serials, not external accounts. A
    // duplicate or invalid browser identity must not authorize an audit.
    private static boolean auditLiveValid(Collection<Integer> live) {
        return live != null && live.stream().allMatch(id -> id != null && id > 0)
                && new LinkedHashSet<>(live).size() == live.size();
    }
    private Audit currentAudit(long id, String digest, Collection<Integer> live) {
        if (!auditLiveValid(live)) { audit = null; return null; }
        participants(live);
        var current = audit;
        if (current == null || current.brief.id() != id || !current.brief.sha256().equals(digest))
            return null;
        if (!hasIntent(current.a.serial(), current.brief.repository(), Scope.AUDIT_READ, live)
                || !hasIntent(current.b.serial(), current.brief.repository(), Scope.AUDIT_READ, live)
                || !current.a.equals(auditMember(current.a.serial()))
                || !current.b.equals(auditMember(current.b.serial()))) {
            audit = null;
            return null;
        }
        return current;
    }
    // Owner explicitly selects one recipient, then an eventual UI must still
    // show an exact preview and recheck this capture immediately before copy.
    // Preparing a packet does not prove it was sent, read or reviewed.
    AuditBrief prepareAuditBrief(long id, String digest, int recipient, Collection<Integer> live) {
        var current = currentAudit(id, digest, live);
        if (current == null || (recipient != current.a.serial() && recipient != current.b.serial())
                || current.reviews.containsKey(recipient)) return null;
        current.prepared.add(recipient);
        return current.brief;
    }
    boolean auditBriefCurrent(long id, String digest, int recipient, Collection<Integer> live) {
        var current = currentAudit(id, digest, live);
        return current != null && current.prepared.contains(recipient)
                && !current.reviews.containsKey(recipient);
    }
    // Reopen the local audit after returning from a tab. No individual review
    // text is exposed here, until auditPair establishes both accepted slots.
    AuditProgress auditProgress(Collection<Integer> live) {
        var snapshot = audit;
        if (snapshot == null) return null;
        var current = currentAudit(snapshot.brief.id(), snapshot.brief.sha256(), live);
        if (current == null) return null;
        return new AuditProgress(current.brief, current.a, current.b,
                current.copied.contains(current.a.serial()), current.copied.contains(current.b.serial()),
                current.reviews.containsKey(current.a.serial()), current.reviews.containsKey(current.b.serial()));
    }
    // UI calls only after its explicit copy operation succeeds. This receipt
    // does not prove a paste, a send, a read, or an external identity.
    boolean recordAuditCopy(long id, String digest, int recipient, Collection<Integer> live) {
        var current = currentAudit(id, digest, live);
        if (current == null || !current.prepared.contains(recipient)
                || current.reviews.containsKey(recipient)) return false;
        current.copied.add(recipient);
        return true;
    }
    boolean importCopiedAuditReview(long id, String digest, int source, String manual, Collection<Integer> live) {
        var current = currentAudit(id, digest, live);
        return current != null && current.copied.contains(source)
                && importAuditReview(id, digest, source, manual, live);
    }
    // Import each separately selected owner-asserted answer exactly once.
    // No answer is exposed via auditPair until both have arrived.
    boolean importAuditReview(long id, String digest, int source, String manual, Collection<Integer> live) {
        var current = currentAudit(id, digest, live);
        String review = auditText(manual);
        // Every import path requires the exact successful local copy receipt.
        // Preparation only identifies a preview; it cannot prove clipboard use.
        if (current == null || review == null || !current.prepared.contains(source)
                || !current.copied.contains(source) || current.reviews.containsKey(source)) return false;
        var member = source == current.a.serial() ? current.a : current.b;
        current.reviews.put(source, new AuditReview(member, review));
        return true;
    }
    AuditPair auditPair(long id, String digest, Collection<Integer> live) {
        var current = currentAudit(id, digest, live);
        if (current == null || current.reviews.size() != 2) return null;
        return new AuditPair(current.brief, current.reviews.get(current.a.serial()),
                current.reviews.get(current.b.serial()));
    }
    // Explicit owner assessment only; no automatic verdict or executable patch.
    AuditReconciliation reconcileAudit(long id, String digest, String agreement, String dissent,
                                         Collection<Integer> live) {
        var pair = auditPair(id, digest, live);
        String a = auditText(agreement), d = auditText(dissent);
        return pair == null || a == null || d == null ? null : new AuditReconciliation(pair, a, d);
    }
    void cancelAudit() { audit = null; }
    private static String auditText(String manual) {
        // Java UTF-8 would silently substitute malformed UTF-16. Reject instead
        // so the digest commits to the exact approved content on both platforms.
        if (manual == null || !java.nio.charset.StandardCharsets.UTF_8.newEncoder().canEncode(manual)
                || manual.codePoints().allMatch(c -> Character.isWhitespace(c) || Character.isSpaceChar(c)))
            return null;
        return normalize(Kind.TEXT, manual);
    }
    // SHA-256 over four UTF-8 fields, each prefixed by unsigned 32-bit big-endian
    // byte length. Exact text, no normalization; repo and commit canonicalized above.
    private static String auditDigest(String repository, String commit, String brief) {
        try {
            var hash = java.security.MessageDigest.getInstance("SHA-256");
            for (String field : List.of("nexus-audit-v1", repository, commit, brief)) {
                byte[] bytes = field.getBytes(java.nio.charset.StandardCharsets.UTF_8);
                hash.update(java.nio.ByteBuffer.allocate(4).putInt(bytes.length).array());
                hash.update(bytes);
            }
            var hex = new StringBuilder(64);
            for (byte b : hash.digest()) {
                hex.append(Character.forDigit((b >>> 4) & 15, 16));
                hex.append(Character.forDigit(b & 15, 16));
            }
            return hex.toString();
        } catch (java.security.NoSuchAlgorithmException e) {
            throw new IllegalStateException("SHA-256 unavailable", e);
        }
    }

    Preview preview(int recipient, Kind kind, String manuallyEntered, Collection<Integer> live) {
        if (!participants(live).contains(recipient)) return null;
        String payload = normalize(kind, manuallyEntered);
        return payload == null ? null : new Preview(recipient, kind, payload, revision);
    }

    private static String normalize(Kind kind, String manuallyEntered) {
        if (kind == null || manuallyEntered == null
                || manuallyEntered.length() > MAX_TEXT || manuallyEntered.trim().isEmpty()
                || manuallyEntered.chars().anyMatch(c -> Character.isISOControl(c)
                    && c != '\n' && c != '\r' && c != '\t')
                || OBVIOUS_SECRET.matcher(manuallyEntered).find()) return null;

        String payload = manuallyEntered;
        if (kind == Kind.PUBLIC_LINK) {
            payload = CleanPublicCopy.sanitize(manuallyEntered.trim());
            if (payload == null || OBVIOUS_SECRET.matcher(payload).find()) return null;
            // Do not create a shareable locator for our own managed private Access or login surface.
            var site = new HttpsNavigation().parse(payload);
            if (site == null || site.origin().equals("https://aivexus.pages.dev")
                    || site.origin().endsWith(".aivexus.pages.dev")
                    || site.origin().endsWith(".cloudflareaccess.com")) return null;
        }
        return payload;
    }

    boolean stillCurrent(Preview preview, Collection<Integer> live) {
        return preview != null && participants(live).contains(preview.recipient())
                && preview.revision() == revision;
    }
}
