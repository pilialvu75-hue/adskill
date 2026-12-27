using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace AdsKill.Windows;

// Browser-local serials only, never URLs, titles, identities or account grants.
internal sealed class NexusGroup
{
    internal enum Kind { Text, PublicLink }
    internal enum Role { Owner, Evidence, External }
    internal enum Alias { None, Dudu, ChatGPT, Gemini, Claude, Grok, GitHub, AiCoder, WhatsApp, YouTube }
    internal enum Scope { AuditRead, Propose, BranchPr, Merge }
    internal sealed record Message(long Id, int Source, Alias Label, string CustomLabel, Role Role, Kind Kind, string Payload);
    internal sealed record Intent(int Participant, string Repository, Scope Scope);
    internal sealed record Preview(int Recipient, Kind Kind, string Payload, long Revision);

    // Manual-only audit foundation. Labels/response provenance are owner assertions,
    // never authenticated external identities. No transport, persistence or GitHub grant.
    internal sealed record AuditMember(int Serial, Alias Label, string CustomLabel);
    internal sealed record AuditBrief(long Id, string Repository, string Commit, string Brief, string Sha256);
    internal sealed record AuditReview(AuditMember Member, string OwnerImportedText);
    internal sealed record AuditPair(AuditBrief Brief, AuditReview ReviewerA, AuditReview ReviewerB);
    internal sealed record AuditReconciliation(AuditPair Pair, string Agreement, string Dissent);
    internal sealed record AuditStatus(AuditBrief Brief, AuditMember A, AuditMember B,
                                      bool PreparedA, bool PreparedB, bool CopiedA, bool CopiedB,
                                      bool ImportedA, bool ImportedB);
    private sealed class Audit
    {
        internal readonly AuditBrief Brief;
        internal readonly AuditMember A, B;
        internal readonly HashSet<int> Prepared = [];
        internal readonly HashSet<int> Copied = [];
        internal readonly Dictionary<int, AuditReview> Reviews = [];
        internal Audit(AuditBrief brief, AuditMember a, AuditMember b)
        {
            Brief = brief; A = a; B = b;
        }
    }
    private long _auditId;
    private Audit? _audit;
    private static readonly UTF8Encoding AuditUtf8 = new(false, true);

    // File audit has separate revocation identity: existing generic preview
    // semantics are unchanged. Only the exact live recipient can receive it.
    internal sealed record FileAuditTicket(int Source, int Recipient, NexusGitHubFile.Request Request, long Revision, object IntentEpoch);
    private object _fileIntentEpoch = new();
    internal FileAuditTicket? PrepareFileAudit(int source, int recipient, NexusGitHubFile.Request request, IReadOnlyCollection<int> live) {
        if (source == recipient || !Participants(live).Contains(source) ||
            NexusGitHubFile.ParseApi(request.ApiUrl) != request ||
            !HasIntent(recipient,request.Repository,Scope.AuditRead,live)) return null;
        return new(source,recipient,request,_revision,_fileIntentEpoch);
    }
    internal bool FileAuditCurrent(FileAuditTicket ticket,IReadOnlyCollection<int> live) =>
        Participants(live).Contains(ticket.Source) && ticket.Source!=ticket.Recipient &&
        ticket.Revision==_revision && ReferenceEquals(ticket.IntentEpoch,_fileIntentEpoch) &&
        HasIntent(ticket.Recipient,ticket.Request.Repository,Scope.AuditRead,live);
    // Gemini is an explicit local preset, never a verified account identity.
    internal bool GeminiFileAuditCurrent(FileAuditTicket ticket,IReadOnlyCollection<int> live) =>
        FileAuditCurrent(ticket,live) && Label(ticket.Recipient)==Alias.Gemini;
    internal static bool PublicAuditFileTextSafe(string text) {
        if (text.Length>NexusGitHubFile.MaxFileBytes || ObviousSecret.IsMatch(text)) return false;
        foreach (var rune in text.EnumerateRunes()) {
            var category=Rune.GetUnicodeCategory(rune);
            if (category is UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator ||
                (category==UnicodeCategory.Control && rune.Value is not (9 or 10 or 13))) return false;
        }
        return true;
    }

    private const int MaxTabs = 4;
    private const int MaxText = 2000;
    private const int MaxMessages = 20;
    private const int MaxIntents = 32;
    private static readonly Regex ObviousSecret = new(
        @"(?:-----BEGIN [^-]+PRIVATE KEY-----|\bgh[pousr]_[A-Za-z0-9_]{12,}|\bgithub_pat_[A-Za-z0-9_]{12,}|\bsk-[A-Za-z0-9_-]{12,}|(?:authorization|cookie|api[_ -]?key|password|token)\s*[:=]\s*[^\s]+|\bBearer\s+[^\s]+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline);
    private static readonly HashSet<string> Sensitive = new(StringComparer.OrdinalIgnoreCase) {
        "auth", "authenticate", "authentication", "authorize", "cas", "callback", "login", "log-in",
        "logout", "oauth", "oauth2", "oidc", "openid", "openid-connect", "password", "passkey",
        "recover", "reset", "saml", "signin", "sign-in", "signout", "sign-out", "sso", "token",
        "verification", "verify", "cdn-cgi", ".well-known"
    };
    private readonly List<int> _participants = [];
    private readonly Dictionary<int, Alias> _aliases = [];
    private readonly Dictionary<int, string> _customLabels = [];
    private readonly List<Message> _messages = [];
    private readonly HashSet<Intent> _intents = [];
    private long _revision, _messageId;

    internal IReadOnlyList<int> Participants(IReadOnlyCollection<int> live)
    {
        if (_participants.RemoveAll(id => !live.Contains(id)) != 0) { _revision++; Prune(); }
        return _participants.ToArray();
    }
    internal bool Select(IEnumerable<int> requested, IReadOnlyCollection<int> live)
    {
        var next = requested.Distinct().ToArray();
        if (next.Length > MaxTabs || next.Any(id => id <= 0 || !live.Contains(id))) return false;
        if (!_participants.ToHashSet().SetEquals(next)) {
            _participants.Clear(); _participants.AddRange(next); _revision++; Prune();
        }
        return true;
    }
    internal void Forget(int id) { if (_participants.Remove(id)) { _revision++; Prune(); } }
    private void Prune()
    {
        _audit = null;
        foreach (var key in _aliases.Keys.Where(id => !_participants.Contains(id)).ToArray()) _aliases.Remove(key);
        foreach (var key in _customLabels.Keys.Where(id => !_participants.Contains(id)).ToArray()) _customLabels.Remove(key);
        _intents.RemoveWhere(i => !_participants.Contains(i.Participant));
    }
    internal void Clear()
    {
        _participants.Clear(); _aliases.Clear(); _customLabels.Clear(); _messages.Clear(); _intents.Clear(); _audit = null; _revision++;
    }
    internal Alias Label(int id) => _aliases.GetValueOrDefault(id, Alias.None);
    internal bool SetLabel(int id, Alias label, IReadOnlyCollection<int> live)
    {
        if (!Enum.IsDefined(label) || !Participants(live).Contains(id)) return false;
        _customLabels.Remove(id);
        if (label == Alias.None) _aliases.Remove(id); else _aliases[id] = label;
        _audit = null;
        _revision++;
        return true;
    }
    internal string CustomLabel(int id) => _customLabels.GetValueOrDefault(id, "");
    internal bool SetCustomLabel(int id, string? input, IReadOnlyCollection<int> live)
    {
        if (!Participants(live).Contains(id) || input is null) return false;
        // Validate the original name before Trim erases edge controls or
        // separators. Supplementary Unicode code points remain supported.
        foreach (var rune in input.EnumerateRunes())
            if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format
                or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator) return false;
        var label = input.Trim();
        if (label.Length == 0 || label.Length > 32 || label.Contains("://", StringComparison.Ordinal) ||
            label.Contains('@') || ObviousSecret.IsMatch(label)) return false;
        _aliases.Remove(id);
        _customLabels[id] = label;
        _audit = null;
        _revision++;
        return true;
    }
    internal IReadOnlyList<Message> Messages => _messages.ToArray();
    internal void ClearMessages() { _messages.Clear(); _audit = null; _revision++; }

    internal Message? Add(Role role, int source, Kind kind, string manual, IReadOnlyCollection<int> live)
    {
        Participants(live);
        if (!Enum.IsDefined(role) || _messages.Count >= MaxMessages ||
            (role == Role.Owner ? source != 0 : !_participants.Contains(source))) return null;
        var payload = Normalize(kind, manual);
        if (payload is null) return null;
        var message = new Message(++_messageId, source, Label(source), CustomLabel(source), role, kind, payload);
        _messages.Add(message);
        return message;
    }
    internal Preview? Forward(long messageId, int recipient, IReadOnlyCollection<int> live)
    {
        if (!Participants(live).Contains(recipient)) return null;
        var message = _messages.FirstOrDefault(m => m.Id == messageId);
        return message is null ? null : Prepare(recipient, message.Kind, message.Payload, live);
    }
    internal static bool RepositoryValid(string? repo) =>
        repo is not null && Regex.IsMatch(repo, @"\A[A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9][A-Za-z0-9._-]{0,99}\z")
        && !repo.Contains("..", StringComparison.Ordinal);

    // Flags are revocable local planning reminders, not GitHub permissions.
    internal bool ReplaceIntents(int member, string repo, IEnumerable<Scope> desired, IReadOnlyCollection<int> live)
    {
        if (!Participants(live).Contains(member) || !RepositoryValid(repo)) return false;
        var scopes = desired.Distinct().ToArray();
        if (scopes.Any(scope => !Enum.IsDefined(scope))) return false;
        var canonical = repo.ToLowerInvariant();
        var next = _intents.Where(i => i.Participant != member || i.Repository != canonical).ToHashSet();
        foreach (var scope in scopes) next.Add(new(member, canonical, scope));
        if (next.Count > MaxIntents) return false;
        if (!_intents.SetEquals(next)) { _audit = null; _fileIntentEpoch = new(); }
        _intents.Clear(); _intents.UnionWith(next);
        return true;
    }
    internal bool HasIntent(int member, string repo, Scope scope, IReadOnlyCollection<int> live) =>
        Participants(live).Contains(member) && RepositoryValid(repo) && Enum.IsDefined(scope) &&
        _intents.Contains(new(member, repo.ToLowerInvariant(), scope));
    internal void RevokeIntents(int member, string repo, IReadOnlyCollection<int> live)
    {
        if (Participants(live).Contains(member) && RepositoryValid(repo) &&
            _intents.RemoveWhere(i => i.Participant == member && i.Repository.Equals(repo, StringComparison.OrdinalIgnoreCase)) != 0)
            { _audit = null; _fileIntentEpoch = new(); }
    }
    // Freeze *only* user-entered evidence. The same canonical packet goes to A and B.
    // These are local planning permissions; no external access or send is granted.
    internal AuditBrief? StartAudit(string repository, string? commit, string? manualBrief,
                                    int reviewerA, int reviewerB, IReadOnlyCollection<int> live)
    {
        Participants(live);
        var brief = AuditText(manualBrief);
        if (!RepositoryValid(repository) || commit is null || !Regex.IsMatch(commit, @"\A[0-9a-fA-F]{40}\z") ||
            brief is null || reviewerA == reviewerB ||
            !HasIntent(reviewerA, repository, Scope.AuditRead, live) ||
            !HasIntent(reviewerB, repository, Scope.AuditRead, live) ||
            _auditId == long.MaxValue) return null;
        var repo = repository.ToLowerInvariant();
        var sha = commit.ToLowerInvariant();
        var packet = new AuditBrief(++_auditId, repo, sha, brief, AuditDigest(repo, sha, brief));
        _audit = new Audit(packet, GetAuditMember(reviewerA), GetAuditMember(reviewerB));
        return packet;
    }
    private AuditMember GetAuditMember(int serial) => new(serial, Label(serial), CustomLabel(serial));
    private Audit? CurrentAudit(long id, string digest, IReadOnlyCollection<int> live)
    {
        Participants(live);
        var current = _audit;
        if (current is null || current.Brief.Id != id || current.Brief.Sha256 != digest) return null;
        if (!HasIntent(current.A.Serial, current.Brief.Repository, Scope.AuditRead, live) ||
            !HasIntent(current.B.Serial, current.Brief.Repository, Scope.AuditRead, live) ||
            current.A != GetAuditMember(current.A.Serial) || current.B != GetAuditMember(current.B.Serial)) {
            _audit = null;
            return null;
        }
        return current;
    }
    // Resume the same in-memory audit after the owner has visited a reviewer tab.
    // No answer text is exposed until both imports are complete.
    internal AuditStatus? GetAuditStatus(IReadOnlyCollection<int> live)
    {
        if (_audit is not { } active) return null;
        var current = CurrentAudit(active.Brief.Id, active.Brief.Sha256, live);
        return current is null ? null : new AuditStatus(current.Brief, current.A, current.B,
            current.Prepared.Contains(current.A.Serial), current.Prepared.Contains(current.B.Serial),
            current.Copied.Contains(current.A.Serial), current.Copied.Contains(current.B.Serial),
            current.Reviews.ContainsKey(current.A.Serial), current.Reviews.ContainsKey(current.B.Serial));
    }
    // Owner explicitly selects one recipient, then an eventual UI must still
    // show an exact preview and recheck this capture immediately before copy.
    // Preparing a packet does not prove it was sent, read or reviewed.
    internal AuditBrief? PrepareAuditBrief(long id, string digest, int recipient, IReadOnlyCollection<int> live)
    {
        var current = CurrentAudit(id, digest, live);
        if (current is null || (recipient != current.A.Serial && recipient != current.B.Serial)) return null;
        current.Prepared.Add(recipient);
        return current.Brief;
    }
    internal bool AuditBriefCurrent(long id, string digest, int recipient, IReadOnlyCollection<int> live)
    {
        var current = CurrentAudit(id, digest, live);
        return current is not null && current.Prepared.Contains(recipient);
    }
    // The local UI records this only after Clipboard.SetText succeeds.
    // It is not proof of paste, external send, read, response or identity.
    internal bool RecordAuditCopy(long id, string digest, int recipient, IReadOnlyCollection<int> live)
    {
        var current = CurrentAudit(id, digest, live);
        if (current is null || !current.Prepared.Contains(recipient)) return false;
        current.Copied.Add(recipient);
        return true;
    }
    // Import each separately selected owner-asserted answer exactly once.
    // No answer is exposed via AuditPair until both have arrived.
    internal bool ImportAuditReview(long id, string digest, int source, string? manual, IReadOnlyCollection<int> live)
    {
        var current = CurrentAudit(id, digest, live);
        var review = AuditText(manual);
        if (current is null || review is null || !current.Copied.Contains(source) ||
            current.Reviews.ContainsKey(source)) return false;
        var member = source == current.A.Serial ? current.A : current.B;
        current.Reviews.Add(source, new AuditReview(member, review));
        return true;
    }
    internal AuditPair? GetAuditPair(long id, string digest, IReadOnlyCollection<int> live)
    {
        var current = CurrentAudit(id, digest, live);
        if (current is null || current.Reviews.Count != 2) return null;
        return new AuditPair(current.Brief, current.Reviews[current.A.Serial], current.Reviews[current.B.Serial]);
    }
    // Explicit owner assessment only; no automatic verdict or executable patch.
    internal AuditReconciliation? ReconcileAudit(long id, string digest, string? agreement, string? dissent,
                                                IReadOnlyCollection<int> live)
    {
        var pair = GetAuditPair(id, digest, live);
        var a = AuditText(agreement); var d = AuditText(dissent);
        return pair is null || a is null || d is null ? null : new AuditReconciliation(pair, a, d);
    }
    internal void CancelAudit() { _audit = null; }
    private static string? AuditText(string? manual)
    {
        var payload = Normalize(Kind.Text, manual);
        if (payload is null) return null;
        // Reject malformed UTF-16 instead of substituting a replacement character.
        try { _ = AuditUtf8.GetByteCount(payload); }
        catch (EncoderFallbackException) { return null; }
        return payload;
    }
    // SHA-256 over four UTF-8 fields, each prefixed by unsigned 32-bit big-endian
    // byte length. Exact text, no normalization; repo and commit canonicalized above.
    private static string AuditDigest(string repository, string commit, string brief)
    {
        using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(
            System.Security.Cryptography.HashAlgorithmName.SHA256);
        Span<byte> length = stackalloc byte[4];
        foreach (var field in new[] { "nexus-audit-v1", repository, commit, brief }) {
            var bytes = AuditUtf8.GetBytes(field);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(length, (uint)bytes.Length);
            hash.AppendData(length);
            hash.AppendData(bytes);
        }
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    private Preview? Prepare(int recipient, Kind kind, string manual, IReadOnlyCollection<int> live)
    {
        if (!Participants(live).Contains(recipient)) return null;
        var payload = Normalize(kind, manual);
        return payload is null ? null : new(recipient, kind, payload, _revision);
    }
    internal bool StillCurrent(Preview? preview, IReadOnlyCollection<int> live) => preview is not null &&
        Participants(live).Contains(preview.Recipient) && preview.Revision == _revision;

    private static string? Normalize(Kind kind, string? input)
    {
        if (!Enum.IsDefined(kind) || input is null || input.Length > MaxText || string.IsNullOrWhiteSpace(input) ||
            input.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t')) ||
            ObviousSecret.IsMatch(input)) return null;
        if (kind == Kind.Text) return input;
        return CleanLink(input.Trim());
    }
    // Same restrictive syntactic public-link policy as Android; no DNS or
    // account/private status claim. Strip query/fragment only after validation.
    private static string? CleanLink(string text)
    {
        if (!text.StartsWith("https://", StringComparison.Ordinal) || text.Any(c => c <= 32 || c >= 127 || c == '\\') ||
            !Uri.TryCreate(text, UriKind.Absolute, out var u) || u.Scheme != "https" ||
            u.UserInfo.Length != 0 || !u.IsDefaultPort || u.HostNameType != UriHostNameType.Dns)
            return null;
        var authorityEnd = text.IndexOfAny(['/', '?', '#'], 8);
        if (authorityEnd < 0) authorityEnd = text.Length;
        var authority = text[8..authorityEnd];
        var host = u.Host.ToLowerInvariant();
        if (!authority.Equals(host, StringComparison.OrdinalIgnoreCase) &&
            !authority.Equals(host + ":443", StringComparison.OrdinalIgnoreCase)) return null;
        if (!host.Contains('.') || host.EndsWith('.') || Regex.IsMatch(host, @"\A[0-9.]+\z") ||
            Regex.IsMatch(host, @"\.(local|localhost|internal|test|invalid|example|onion|home\.arpa)\z") ||
            host is "example.com" or "example.net" or "example.org" ||
            host == "aivexus.pages.dev" || host.EndsWith(".aivexus.pages.dev") || host.EndsWith(".cloudflareaccess.com")) return null;
        var first = host.Split('.')[0];
        if (Sensitive.Contains(first) || first == "accounts" || first.StartsWith("login-", StringComparison.Ordinal)) return null;
        var path = text[authorityEnd..].Split('?', '#')[0];
        if (path.Length == 0) path = "/";
        if (path.Contains('%') || Regex.Split(path.ToLowerInvariant(), @"[/;.:@_+=]+").Any(Sensitive.Contains) ||
            path.Split('/').Any(part => part is "." or "..")) return null;
        var clean = "https://" + host + path;
        return !ObviousSecret.IsMatch(clean) && BrowserAddress.TryAddress(clean, out _) ? clean : null;
    }
}
