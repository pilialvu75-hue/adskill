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
    record ExcerptSource(int participant, long revision) {}
    record IntentPermission(int participant, String repository, Scope scope) {}
    record Preview(int recipient, Kind kind, String payload, long revision) {}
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
        revision++;
    }
    Alias alias(int participant) { return aliases.getOrDefault(participant, Alias.NONE); }
    boolean label(int participant, Alias alias, Collection<Integer> live) {
        if (alias == null || !participants(live).contains(participant)) return false;
        customLabels.remove(participant);
        if (alias == Alias.NONE) aliases.remove(participant); else aliases.put(participant, alias);
        revision++;
        return true;
    }
    String customLabel(int participant) { return customLabels.getOrDefault(participant, ""); }
    boolean labelCustom(int participant, String input, Collection<Integer> live) {
        if (!participants(live).contains(participant) || input == null) return false;
        String label = input.trim();
        if (label.isEmpty() || label.length() > 32 || label.codePoints().anyMatch(c ->
                Character.isISOControl(c) || Character.getType(c) == Character.FORMAT)
                || label.contains("://") || label.contains("@") || OBVIOUS_SECRET.matcher(label).find()) return false;
        aliases.remove(participant);
        customLabels.put(participant, label);
        revision++;
        return true;
    }
    int messageCount() { return messages.size(); }
    List<Message> messages() { return java.util.Collections.unmodifiableList(new java.util.ArrayList<>(messages)); }
    void clearMessages() { messages.clear(); revision++; }
    Message add(Role role, int source, Kind kind, String manual, Collection<Integer> live) {
        participants(live);
        if (role == null || messages.size() >= 20 || (role == Role.OWNER ? source != 0 : !participants.contains(source))) return null;
        var payload = normalize(kind, manual);
        if (payload == null) return null;
        var message = new Message(++messageId, source, alias(source), customLabel(source), role, kind, payload);
        messages.add(message);
        return message;
    }
    ExcerptSource beginExcerpt(int source, Collection<Integer> live) {
        return participants(live).contains(source) ? new ExcerptSource(source, revision) : null;
    }
    Message addExcerpt(ExcerptSource source, String manual, boolean stillSameTab, Collection<Integer> live) {
        participants(live);
        if (!stillSameTab || source == null || source.revision() != revision
                || !participants.contains(source.participant())) return null;
        return add(Role.EVIDENCE, source.participant(), Kind.TEXT, manual, live);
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
            localIntents.add(p);
        } else localIntents.remove(p);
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
        localIntents.clear();
        localIntents.addAll(next);
        return true;
    }
    boolean hasIntent(int member, String repository, Scope scope, Collection<Integer> live) {
        return participants(live).contains(member) && repositoryValid(repository) && scope != null
                && localIntents.contains(new IntentPermission(member, repository.toLowerCase(java.util.Locale.ROOT), scope));
    }
    void revokeIntent(int member, String repository, Collection<Integer> live) {
        if (participants(live).contains(member) && repositoryValid(repository))
            localIntents.removeIf(p -> p.participant() == member && p.repository().equalsIgnoreCase(repository));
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
