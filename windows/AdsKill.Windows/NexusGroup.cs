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
    internal sealed record FileAuditTicket(int Source, int Recipient, NexusGitHubFile.Request Request, long Revision, object IntentEpoch, object? BatchIdentity = null);
    private object _fileIntentEpoch = new();
    internal FileAuditTicket? PrepareFileAudit(int source, int recipient, NexusGitHubFile.Request request, IReadOnlyCollection<int> live) {
        if (source == recipient || !Participants(live).Contains(source) ||
            NexusGitHubFile.ParseApi(request.ApiUrl) != request ||
            !HasIntent(recipient,request.Repository,Scope.AuditRead,live)) return null;
        return new(source,recipient,request,_revision,_fileIntentEpoch,CurrentFileBatch(live)?.Identity);
    }
    internal bool FileAuditCurrent(FileAuditTicket ticket,IReadOnlyCollection<int> live) =>
        Participants(live).Contains(ticket.Source) && ticket.Source!=ticket.Recipient &&
        ticket.Revision==_revision && ReferenceEquals(ticket.IntentEpoch,_fileIntentEpoch) &&
        HasIntent(ticket.Recipient,ticket.Request.Repository,Scope.AuditRead,live);
    // Inventory selection foundation only: no route, network, file read,
    // copy, send or audit completion is granted by this local ticket.
    // A future verified transport must cancel its own scope token on revoke,
    // and bind its genuine completed Outcome receipt to this exact issued ticket.
    internal sealed record RepositoryIndexTicket(int Source,int Recipient,
        string Repository,string Commit,long Revision,object IntentEpoch);
    private RepositoryIndexTicket? _issuedRepositoryIndex;
    private sealed class AttachedRepositoryIndex(RepositoryIndexTicket ticket,NexusGitHubTreeIndex.Index inventory,
        Alias label,string customLabel)
    {
        internal readonly RepositoryIndexTicket Ticket=ticket;
        internal readonly NexusGitHubTreeIndex.Index Inventory=inventory;
        internal readonly Alias Label=label;
        internal readonly string CustomLabel=customLabel;
        internal readonly HashSet<string> LocallyVerified=new(StringComparer.Ordinal);
        internal int FinishedBatches;
        internal int ClipboardCompletedBatches;
        internal int OwnerDeclaredCompletedBatches;
        internal string? PreviousPacketSha256;
    }
    private AttachedRepositoryIndex? _attachedRepositoryIndex;
    internal RepositoryIndexTicket? PrepareRepositoryIndex(int source,int recipient,
        string repository,string? commit,bool ownerConfirmedPublic,IReadOnlyCollection<int> live) {
        if (!ownerConfirmedPublic || source==recipient || !Participants(live).Contains(source) ||
            !RepositoryValid(repository) || commit is null || !Regex.IsMatch(commit,@"\A[a-f0-9]{40}\z") ||
            !HasIntent(recipient,repository,Scope.AuditRead,live) || CurrentFileBatch(live) is not null ||
            CurrentRepositoryIndex(live) is not null) return null;
        _issuedPlanSelection=null;
        return _issuedRepositoryIndex=new(source,recipient,repository,commit,_revision,_fileIntentEpoch);
    }
    internal void CancelRepositoryIndex(RepositoryIndexTicket ticket) {
        if(ReferenceEquals(ticket,_issuedRepositoryIndex))_issuedRepositoryIndex=null;
    }
    // A canceled native entry may have attached just before its caller
    // closed. Roll back only that exact unpublished, unused attachment.
    internal void RollbackRepositoryIndex(RepositoryIndexTicket ticket) {
        if(_fileBatch is null&&ReferenceEquals(ticket,_attachedRepositoryIndex?.Ticket)) {
            _attachedRepositoryIndex=null;_issuedPlanSelection=null;
        }
    }
    internal bool RepositoryIndexCurrent(RepositoryIndexTicket ticket,IReadOnlyCollection<int> live) =>
        ticket is not null && ReferenceEquals(ticket,_issuedRepositoryIndex) &&
        Participants(live).Contains(ticket.Source) && ticket.Source!=ticket.Recipient &&
        ticket.Revision==_revision && ReferenceEquals(ticket.IntentEpoch,_fileIntentEpoch) &&
        HasIntent(ticket.Recipient,ticket.Repository,Scope.AuditRead,live);

    // Native receipt only. The caller must pass the exact issued live ticket;
    // a synthetic or direct-transport Outcome is never an authorization.
    internal bool AttachRepositoryIndex(RepositoryIndexTicket ticket,
        NexusGitHubTreeNativeRunner.InventoryReceipt? receipt,IReadOnlyCollection<int> live) {
        if (receipt is null || !RepositoryIndexCurrent(ticket,live) || CurrentFileBatch(live) is not null ||
            receipt.Take(ticket) is not { } inventory) return false;
        // Take consumes the capability. Recheck exact live authority and the
        // external revocation token after group checks, before local attachment.
        if (!ValidRepositoryIndex(ticket,inventory) || !RepositoryIndexCurrent(ticket,live) ||
            CurrentFileBatch(live) is not null || receipt.IsRevoked) return false;
        _issuedRepositoryIndex=null;_issuedPlanSelection=null;
        _attachedRepositoryIndex=new(ticket,inventory,Label(ticket.Recipient),CustomLabel(ticket.Recipient));
        if (receipt.IsRevoked) {_attachedRepositoryIndex=null;return false;}
        return true;
    }
    private static bool ValidRepositoryIndex(RepositoryIndexTicket ticket,NexusGitHubTreeIndex.Index inventory) =>
        RepositoryValid(inventory.Repository) &&
        string.Equals(inventory.Repository,ticket.Repository,StringComparison.OrdinalIgnoreCase) &&
        inventory.Commit==ticket.Commit && inventory.TreeSha is not null && Regex.IsMatch(inventory.TreeSha,@"\A[a-f0-9]{40}\z") &&
        inventory.Rows>=0 && inventory.Rows<=NexusGitHubTreeIndex.MaxRows &&
        inventory.Directories>=0 && inventory.ExcludedType>=0 && inventory.ExcludedPath>=0 && inventory.ExcludedSize>=0 &&
        (long)inventory.Candidates.Count+inventory.Directories+inventory.ExcludedType+inventory.ExcludedPath+inventory.ExcludedSize==inventory.Rows &&
        inventory.FilesRead==0 &&
        inventory.Candidates.Select(entry=>entry.Path).Distinct(StringComparer.Ordinal).Count()==inventory.Candidates.Count &&
        inventory.Candidates.All(entry=>entry.Path is not null && PublicAuditFileTextSafe(entry.Path) &&
            NexusGitHubTreeIndex.EligiblePath(inventory.Repository,inventory.Commit,entry.Path) &&
            entry.BlobSha is not null && Regex.IsMatch(entry.BlobSha,@"\A[a-f0-9]{40}\z") &&
            entry.Bytes is >=1 and <=NexusGitHubFile.MaxFileBytes);
    private AttachedRepositoryIndex? CurrentRepositoryIndex(IReadOnlyCollection<int> live) {
        var attached=_attachedRepositoryIndex;
        if (attached is null) return null;
        var ticket=attached.Ticket;
        // The native source must be live until receipt consumption. Once
        // consumed, authorized source tabs may rotate; the recipient and
        // its exact local read scope/label must remain unchanged.
        if (!ReferenceEquals(ticket.IntentEpoch,_fileIntentEpoch) ||
            !HasIntent(ticket.Recipient,ticket.Repository,Scope.AuditRead,live) ||
            Label(ticket.Recipient)!=attached.Label || CustomLabel(ticket.Recipient)!=attached.CustomLabel ||
            !ReferenceEquals(attached,_attachedRepositoryIndex)) {
            _attachedRepositoryIndex=null;return null;
        }
        return attached;
    }
    internal sealed record RepositoryIndexSummary(string Repository,string Commit,string TreeSha,
        int Eligible,int Directories,int ExcludedType,int ExcludedPath,int ExcludedSize,int LocallyVerified,int CompletedLocalBatches,
        int ClipboardCompletedBatches,int OwnerDeclaredCompletedBatches);
    internal RepositoryIndexSummary? PrepareIndexedInventorySummary(RepositoryIndexTicket ticket,IReadOnlyCollection<int> live) {
        if (CurrentRepositoryIndex(live) is not { } attached || !ReferenceEquals(ticket,attached.Ticket)) return null;
        var index=attached.Inventory;
        return new(index.Repository,index.Commit,index.TreeSha,index.Candidates.Count,index.Directories,
            index.ExcludedType,index.ExcludedPath,index.ExcludedSize,attached.LocallyVerified.Count,attached.FinishedBatches,
            attached.ClipboardCompletedBatches,attached.OwnerDeclaredCompletedBatches);
    }
    // Local-only paged browsing of eligible metadata. No file content or
    // excluded path names enter this view. Group names are lexical only.
    internal const int IndexedBrowsePageSize=40;
    internal sealed record IndexedPathGroup(string TopLevel,int Eligible,int Pending);
    internal sealed record IndexedBrowsePage(RepositoryIndexTicket Ticket,RepositoryIndexSummary Summary,
        int GroupOffset,int GroupCount,IReadOnlyList<IndexedPathGroup> Groups,
        string? Folder,int FileOffset,int FileCount,IReadOnlyList<NexusGitHubTreeIndex.Entry> Files);
    private static string TopLevelPath(string path) {
        var slash=path.IndexOf('/');
        return slash<0?"":path[..slash];
    }
    private static bool ValidIndexOffset(int offset,int count) =>
        offset>=0 && offset%IndexedBrowsePageSize==0 &&
        (count==0?offset==0:offset<count);
    internal IndexedBrowsePage? PrepareIndexedBrowsePage(int groupOffset,string? folder,int fileOffset,
        IReadOnlyCollection<int> live) {
        if (CurrentFileBatch(live) is not null || CurrentRepositoryIndex(live) is not { } attached ||
            PrepareIndexedInventorySummary(attached.Ticket,live) is not { } summary) return null;
        var groups=attached.Inventory.Candidates.GroupBy(entry=>TopLevelPath(entry.Path),StringComparer.Ordinal)
            .Select(group=>new IndexedPathGroup(group.Key,group.Count(),
                group.Count(entry=>!attached.LocallyVerified.Contains(entry.Path))))
            .OrderBy(group=>group.TopLevel,StringComparer.Ordinal).ToArray();
        if (!ValidIndexOffset(groupOffset,groups.Length) ||
            (folder is not null&&!groups.Any(group=>group.TopLevel==folder))) return null;
        var pending=attached.Inventory.Candidates.Where(entry=>!attached.LocallyVerified.Contains(entry.Path) &&
            (folder is null||TopLevelPath(entry.Path)==folder)).ToArray();
        if (!ValidIndexOffset(fileOffset,pending.Length)) return null;
        return new(attached.Ticket,summary,groupOffset,groups.Length,
            groups.Skip(groupOffset).Take(IndexedBrowsePageSize).ToList().AsReadOnly(),folder,fileOffset,pending.Length,
            pending.Skip(fileOffset).Take(IndexedBrowsePageSize).ToList().AsReadOnly());
    }
    internal NexusGitHubFile.Request? PrepareIndexedPublicFile(RepositoryIndexTicket ticket,
        NexusGitHubTreeIndex.Entry? selected,bool ownerSelected,IReadOnlyCollection<int> live) {
        if (!ownerSelected || selected is null || CurrentRepositoryIndex(live) is not { } attached ||
            !ReferenceEquals(ticket,attached.Ticket) || !attached.Inventory.Candidates.Contains(selected) ||
            selected.Path is null || !PublicAuditFileTextSafe(selected.Path) ||
            !NexusGitHubTreeIndex.EligiblePath(attached.Inventory.Repository,ticket.Commit,selected.Path) ||
            attached.LocallyVerified.Contains(selected.Path)) return null;
        return NexusGitHubFile.ParseApi("https://api.github.com/repos/"+attached.Inventory.Repository+
            "/contents/"+selected.Path+"?ref="+ticket.Commit);
    }
    // Metadata comparison only, not a read receipt or authorization. The
    // file still must pass the existing isolated capture and blob/text guard.
    internal static bool MatchesIndexedFile(NexusGitHubTreeIndex.Index inventory,NexusGitHubFile.Evidence evidence) =>
        string.Equals(inventory.Repository,evidence.Request.Repository,StringComparison.OrdinalIgnoreCase) &&
        inventory.Commit==evidence.Request.Commit &&
        inventory.Candidates.Any(entry=>entry.Path==evidence.Request.Path &&
            entry.BlobSha==evidence.BlobSha && entry.Bytes==evidence.Bytes);

    // Manual public-file batch only. The caller must pass the existing exact
    // isolated capture receipt while source.CompletedCurrent() is true.
    // No new transport, persistence, repository-wide completeness or send.
    internal const int MaxFileBatchFiles = 6;
    internal const int MaxFileBatchPacketBytes = 32768;
    // Six 400-character paths plus CRLF separators; reject overlong input
    // rather than silently truncating it into a different selection.
    internal const int MaxPlannedPathsChars = MaxFileBatchFiles * 402;
    internal sealed record FileBatchPlanSelection(int Recipient,string Repository,string Commit,
        string RawPaths,long Revision,object IntentEpoch,object? InventoryIdentity=null);
    internal sealed record PlannedFileBatchPreview(int Recipient,string Repository,string Commit,
        int Selected,int Verified,string Manifest,string PendingPaths,object BatchIdentity);
    internal sealed record FileBatchPreview(int Recipient,string Repository,string Commit,int Files,
        int PacketBytes,string Packet,object BatchIdentity);
    private sealed class FileBatch(int recipient,string repository,string commit,object intentEpoch)
    {
        internal readonly int Recipient=recipient;
        internal readonly string Repository=repository, Commit=commit;
        internal readonly object IntentEpoch=intentEpoch;
        internal readonly object Identity=new();
        internal readonly List<NexusGitHubFile.Evidence> Files=[];
        internal IReadOnlyList<NexusGitHubFile.Request>? PlannedRequests;
        internal AttachedRepositoryIndex? RepositoryIndex;
        internal bool ClipboardWritten;
        internal bool OwnerDeclaredSubmitted;
    }
    private FileBatch? _fileBatch;
    private FileBatchPlanSelection? _issuedPlanSelection;
    internal bool BeginFileBatch(int recipient,string repository,string? commit,bool ownerConfirmedPublic,
        IReadOnlyCollection<int> live) {
        if (!ownerConfirmedPublic || !RepositoryValid(repository) || commit is null || !Regex.IsMatch(commit,@"\A[a-f0-9]{40}\z") ||
            !HasIntent(recipient,repository,Scope.AuditRead,live) || CurrentFileBatch(live) is not null ||
            CurrentRepositoryIndex(live) is not null) return false;
        _fileBatch=new(recipient,repository,commit,_fileIntentEpoch);return true;
    }
    // A user-entered selection, not repository discovery or file evidence.
    // No browser, clipboard or transport is available at this boundary.
    internal static IReadOnlyList<NexusGitHubFile.Request>? ParsePlannedFileRequests(
        string repository,string? commit,string? rawPaths) {
        if (!RepositoryValid(repository) || commit is null || !Regex.IsMatch(commit,@"\A[a-f0-9]{40}\z") ||
            rawPaths is null || rawPaths.Length is <1 or >MaxPlannedPathsChars) return null;
        var normalized=rawPaths.Replace("\r\n","\n",StringComparison.Ordinal);
        if (normalized.EndsWith('\n')) normalized=normalized[..^1];
        var paths=normalized.Split('\n');
        if (paths.Length is <1 or >MaxFileBatchFiles || paths.Distinct(StringComparer.Ordinal).Count()!=paths.Length) return null;
        var requests=new List<NexusGitHubFile.Request>(paths.Length);
        foreach (var path in paths) {
            if (!NexusGitHubTreeIndex.EligiblePath(repository,commit,path) ||
                NexusGitHubFile.ParseApi("https://api.github.com/repos/"+repository+"/contents/"+path+"?ref="+commit) is not { } request)
                return null;
            requests.Add(request);
        }
        return requests.AsReadOnly();
    }

    internal FileBatchPlanSelection? PrepareFileBatchPlanSelection(int recipient,string repository,string? commit,
        string? rawPaths,IReadOnlyCollection<int> live) {
        _issuedPlanSelection=null;
        if (ParsePlannedFileRequests(repository,commit,rawPaths) is null ||
            CurrentFileBatch(live) is not null || CurrentRepositoryIndex(live) is not null ||
            !HasIntent(recipient,repository,Scope.AuditRead,live)) return null;
        return _issuedPlanSelection=new(recipient,repository,commit!,rawPaths!,_revision,_fileIntentEpoch);
    }

    internal FileBatchPlanSelection? PrepareIndexedFileBatchPlanSelection(RepositoryIndexTicket ticket,
        string? rawPaths,IReadOnlyCollection<int> live) {
        _issuedPlanSelection=null;
        if (CurrentFileBatch(live) is not null || CurrentRepositoryIndex(live) is not { } attached ||
            !ReferenceEquals(ticket,attached.Ticket) ||
            ParsePlannedFileRequests(attached.Inventory.Repository,ticket.Commit,rawPaths) is not { } requests ||
            requests.Any(request=>attached.LocallyVerified.Contains(request.Path) ||
                !attached.Inventory.Candidates.Any(entry=>entry.Path==request.Path))) return null;
        return _issuedPlanSelection=new(ticket.Recipient,attached.Inventory.Repository,ticket.Commit,
            rawPaths!,_revision,_fileIntentEpoch,attached);
    }

    // Preview only: selected metadata and one bounded page of lexical
    // group names/counts. No content has been read by this packet.
    internal sealed record IndexedMetadataPreview(FileBatchPlanSelection Selection,int GroupOffset,
        string Packet,int PacketBytes,string PacketSha256);
    internal IndexedMetadataPreview? PrepareIndexedMetadataPreview(FileBatchPlanSelection? selection,
        int groupOffset,IReadOnlyCollection<int> live) {
        if (selection is null || !ReferenceEquals(selection,_issuedPlanSelection) ||
            selection.Revision!=_revision || !ReferenceEquals(selection.IntentEpoch,_fileIntentEpoch) ||
            CurrentRepositoryIndex(live) is not { } attached || !ReferenceEquals(selection.InventoryIdentity,attached) ||
            PrepareIndexedBrowsePage(groupOffset,null,0,live) is not { } browse ||
            ParsePlannedFileRequests(selection.Repository,selection.Commit,selection.RawPaths) is not { } requests ||
            requests.Any(request=>attached.LocallyVerified.Contains(request.Path) ||
                !attached.Inventory.Candidates.Any(entry=>entry.Path==request.Path))) return null;
        var index=attached.Inventory;
        var text=new StringBuilder("Contesto inventario pubblico (solo metadati, nessun contenuto di file in questo pacchetto).\n")
            .Append("Repository: ").Append(index.Repository).Append("\nCommit: ").Append(index.Commit)
            .Append("\nTree: ").Append(index.TreeSha).Append("\nCandidati eleggibili: ").Append(index.Candidates.Count)
            .Append("; cartelle: ").Append(index.Directories).Append("; esclusi tipo/percorso/dimensione: ")
            .Append(index.ExcludedType).Append('/').Append(index.ExcludedPath).Append('/').Append(index.ExcludedSize).Append('\n')
            .Append("File distinti verificati localmente nei lotti precedenti: ").Append(attached.LocallyVerified.Count)
            .Append("; nessuna analisi esterna dimostrata.\n")
            .Append("Gruppi lessicali di percorsi eleggibili, righe ").Append(browse.GroupOffset+1).Append('-')
            .Append(browse.GroupOffset+browse.Groups.Count).Append(" di ").Append(browse.GroupCount)
            .Append(" (non inferire la funzione dei moduli dai nomi):\n");
        foreach(var group in browse.Groups)
            text.Append(group.TopLevel==""?"(radice)":group.TopLevel+"/").Append(" · ").Append(group.Eligible)
                .Append(" eleggibili, ").Append(group.Pending).Append(" in attesa\n");
        text.Append("File selezionati esplicitamente · non letti in questo pacchetto:\n");
        foreach(var request in requests) {
            var entry=index.Candidates.Single(candidate=>candidate.Path==request.Path);
            text.Append(entry.Path).Append(" · byte ").Append(entry.Bytes).Append(" · Git blob SHA-1 ").Append(entry.BlobSha).Append('\n');
        }
        text.Append("Usa solo i metadati indicati per proporre un ordine di revisione. Non attribuire contenuti o copertura completa. Nessuna modifica automatica.\n");
        var packet=text.ToString();
        var bytes=AuditUtf8.GetByteCount(packet);
        if (bytes>MaxFileBatchPacketBytes) return null;
        return new(selection,groupOffset,packet,bytes,Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(AuditUtf8.GetBytes(packet))).ToLowerInvariant());
    }
    internal string? ConfirmIndexedMetadataCopy(IndexedMetadataPreview? preview,bool ownerConfirmedCopy,IReadOnlyCollection<int> live) =>
        ownerConfirmedCopy && preview is not null &&
        PrepareIndexedMetadataPreview(preview.Selection,preview.GroupOffset,live)==preview?preview.Packet:null;

    internal bool BeginPlannedFileBatch(FileBatchPlanSelection? selection,
        bool ownerConfirmedPublic,IReadOnlyCollection<int> live) {
        if (!ownerConfirmedPublic || selection is null || !ReferenceEquals(selection,_issuedPlanSelection) ||
            CurrentFileBatch(live) is not null || !HasIntent(selection.Recipient,selection.Repository,Scope.AuditRead,live) ||
            selection.Revision!=_revision || !ReferenceEquals(selection.IntentEpoch,_fileIntentEpoch) ||
            ParsePlannedFileRequests(selection.Repository,selection.Commit,selection.RawPaths) is not { } requests) return false;
        AttachedRepositoryIndex? attached=null;
        if (selection.InventoryIdentity is null && CurrentRepositoryIndex(live) is not null) return false;
        if (selection.InventoryIdentity is not null) {
            if (CurrentRepositoryIndex(live) is not { } current || !ReferenceEquals(current,selection.InventoryIdentity) ||
                requests.Any(request=>current.LocallyVerified.Contains(request.Path) ||
                    !current.Inventory.Candidates.Any(entry=>entry.Path==request.Path))) return false;
            attached=current;
        }
        _issuedPlanSelection=null;
        _fileBatch=new(selection.Recipient,selection.Repository,selection.Commit,_fileIntentEpoch) {
            PlannedRequests=requests,RepositoryIndex=attached };
        return true;
    }

    internal void CancelFileBatchPlanSelection(FileBatchPlanSelection selection) {
        if (ReferenceEquals(selection,_issuedPlanSelection)) _issuedPlanSelection=null;
    }

    private static string PlanManifest(FileBatch batch,IReadOnlyList<NexusGitHubFile.Evidence> files) {
        if (batch.PlannedRequests is not { } plan) return "";
        var text=new StringBuilder("Piano scelto da te: ").Append(files.Count).Append('/').Append(plan.Count)
            .Append(batch.RepositoryIndex is null ?
                " file selezionati verificati; totale repository sconosciuto.\n" :
                " file selezionati verificati nel lotto; inventario eleggibile separato.\n");
        foreach (var request in plan) {
            text.Append(request.Path).Append(" · ").Append(files.Any(file=>file.Request==request)?
                "verificato localmente":"non letto, non verificato").Append('\n');
        }
        text.Append("Il piano non è un inventario del repository. Non dedurre contenuti dei percorsi non letti.\n");
        return text.ToString();
    }

    internal PlannedFileBatchPreview? PreparePlannedFileBatch(IReadOnlyCollection<int> live) {
        if (CurrentFileBatch(live) is not { PlannedRequests: { } plan } batch) return null;
        return new(batch.Recipient,batch.Repository,batch.Commit,plan.Count,batch.Files.Count,
            PlanManifest(batch,batch.Files),string.Join("\n",plan.Where(request=>!batch.Files.Any(file=>file.Request==request))
                .Select(request=>request.Path)),batch.Identity);
    }

    // Discard only the selected local lot, not the attached index or prior
    // completed coverage. Full inventory clear is a separate exact-ticket action.
    internal bool IsIndexedFileBatch(PlannedFileBatchPreview? preview,IReadOnlyCollection<int> live) =>
        preview is not null && PreparePlannedFileBatch(live)==preview &&
        CurrentFileBatch(live) is { RepositoryIndex:{ } };
    internal bool CancelIndexedFileBatch(PlannedFileBatchPreview? preview,bool ownerConfirmedLocal,
        IReadOnlyCollection<int> live) {
        if(!ownerConfirmedLocal||!IsIndexedFileBatch(preview,live))return false;
        _fileBatch=null;_issuedPlanSelection=null;return true;
    }
    internal bool ClearIndexedInventory(RepositoryIndexTicket ticket,bool ownerConfirmedLocal,IReadOnlyCollection<int> live) {
        if(!ownerConfirmedLocal||CurrentFileBatch(live) is not null||
            CurrentRepositoryIndex(live) is not { } attached||!ReferenceEquals(ticket,attached.Ticket))return false;
        ClearFileBatch();return true;
    }

    // The returned reference only prepares the existing blank isolated tab.
    // It neither grants a file-audit ticket nor authorizes a navigation.
    internal NexusGitHubFile.Request? PreparePlannedFile(PlannedFileBatchPreview? preview,string path,
        bool ownerSelected,IReadOnlyCollection<int> live) {
        if (!ownerSelected || preview is null || PreparePlannedFileBatch(live)!=preview ||
            CurrentFileBatch(live) is not { PlannedRequests: { } plan } batch) return null;
        return plan.SingleOrDefault(request=>request.Path==path && !batch.Files.Any(file=>file.Request==request));
    }

    // A normal single-file capture is unchanged. Only retention into an active
    // planned batch is constrained by its explicit pending path selection.
    internal bool PlannedRetentionAllowed(int recipient,NexusGitHubFile.Request request,IReadOnlyCollection<int> live) =>
        CurrentFileBatch(live) is not { PlannedRequests: { } plan } batch ||
        (batch.Recipient==recipient && plan.Contains(request) && !batch.Files.Any(file=>file.Request==request));

    private FileBatch? CurrentFileBatch(IReadOnlyCollection<int> live) {
        var batch=_fileBatch;
        if (batch is null) return null;
        if (!HasIntent(batch.Recipient,batch.Repository,Scope.AuditRead,live) ||
            !ReferenceEquals(batch.IntentEpoch,_fileIntentEpoch) ||
            (batch.RepositoryIndex is not null && !ReferenceEquals(CurrentRepositoryIndex(live),batch.RepositoryIndex)) ||
            !ReferenceEquals(batch,_fileBatch)) {
            _fileBatch=null;return null;
        }
        return batch;
    }
    internal void ClearFileBatch() {
        _fileBatch=null;_issuedPlanSelection=null;_issuedRepositoryIndex=null;_attachedRepositoryIndex=null;
    }
    internal bool FileBatchMatches(int recipient,string repository,string commit,IReadOnlyCollection<int> live) =>
        CurrentFileBatch(live) is { } batch && batch.Recipient==recipient &&
        batch.Repository.Equals(repository,StringComparison.OrdinalIgnoreCase) && batch.Commit==commit;
    internal bool HasFileBatch(IReadOnlyCollection<int> live) => CurrentFileBatch(live) is not null;
    private static bool VerifiedBatchEvidence(NexusGitHubFile.Request request,NexusGitHubFile.Evidence evidence) {
        if (evidence.Request!=request || evidence.Bytes<=0 || evidence.Bytes>NexusGitHubFile.MaxFileBytes ||
            string.IsNullOrWhiteSpace(evidence.Text) || !PublicAuditFileTextSafe(evidence.Text)) return false;
        try {
            var data=AuditUtf8.GetBytes(evidence.Text);
            if (data.Length!=evidence.Bytes) return false;
            var header=Encoding.ASCII.GetBytes($"blob {data.Length}\0");
            var combined=header.Concat(data).ToArray();
            return Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(combined)).Equals(evidence.BlobSha,StringComparison.OrdinalIgnoreCase);
        } catch (EncoderFallbackException) { return false; }
    }
    internal bool AppendFileBatch(FileAuditTicket ticket,string? capturedJson,bool ownerConfirmedRetention,
        IReadOnlyCollection<int> live) {
        return ownerConfirmedRetention && NexusGitHubFile.ParseEvidence(ticket.Request,capturedJson) is { } evidence &&
            AppendVerifiedFileBatch(ticket,evidence,true,live);
    }
    // Call only after the existing isolated source.CompletedCurrent() and explicit retention.
    internal bool AppendVerifiedFileBatch(FileAuditTicket ticket,NexusGitHubFile.Evidence evidence,bool ownerConfirmedRetention,
        IReadOnlyCollection<int> live) {
        var batch=CurrentFileBatch(live);
        if (!ownerConfirmedRetention || batch is null || !ReferenceEquals(ticket.BatchIdentity,batch.Identity) ||
            ticket.Recipient!=batch.Recipient || !ticket.Request.Repository.Equals(batch.Repository,StringComparison.OrdinalIgnoreCase) ||
            ticket.Request.Commit!=batch.Commit || !FileAuditCurrent(ticket,live) ||
            batch.Files.Count>=MaxFileBatchFiles || batch.Files.Any(file=>file.Request.Path==ticket.Request.Path) ||
            !PlannedRetentionAllowed(ticket.Recipient,ticket.Request,live) ||
            !VerifiedBatchEvidence(ticket.Request,evidence) ||
            (batch.RepositoryIndex is { } attached &&
                (attached.LocallyVerified.Contains(evidence.Request.Path) ||
                 !MatchesIndexedFile(attached.Inventory,evidence)))) return false;
        var proposed=batch.Files.Append(evidence).ToArray();
        if (AuditUtf8.GetByteCount(FileBatchPacket(batch,proposed))>MaxFileBatchPacketBytes) return false;
        batch.Files.Add(evidence);
        // Any accepted additional file changes the exact packet. Earlier local
        // copy/declaration cannot be promoted to this new preview.
        batch.ClipboardWritten=false;batch.OwnerDeclaredSubmitted=false;return true;
    }
    private static string[] FileLines(string text) {
        var lines=Regex.Split(text,@"\r\n|\r|\n");
        return text.EndsWith('\n')||text.EndsWith('\r')?lines[..^1]:lines;
    }
    private static string FileBatchPacket(FileBatch batch,IReadOnlyList<NexusGitHubFile.Evidence> files) {
        var text=new StringBuilder(batch.RepositoryIndex is null ?
            "Audit file pubblici selezionati · copertura parziale, totale repository sconosciuto.\n" :
            "Audit file pubblici selezionati · copertura contenuti parziale, inventario metadati associato.\n");
        text.Append("Repository: ").Append(batch.Repository).Append("\nCommit richiesto: ").Append(batch.Commit)
            .Append("\nFile verificati localmente: ").Append(files.Count).Append("\nByte sorgente: ").Append(files.Sum(file=>file.Bytes))
            .Append('\n');
        if (batch.RepositoryIndex is { } attached) {
            var index=attached.Inventory;
            text.Append("Inventario pubblico verificato localmente (metadati): tree ").Append(index.TreeSha)
                .Append("\nCartelle: ").Append(index.Directories).Append("; candidati eleggibili: ").Append(index.Candidates.Count)
                .Append("; esclusi per tipo: ").Append(index.ExcludedType).Append("; per percorso: ").Append(index.ExcludedPath)
                .Append("; per dimensione: ").Append(index.ExcludedSize).Append('\n')
                .Append("Lotto locale ").Append(attached.FinishedBatches+1).Append("; file distinti verificati localmente: ")
                .Append(attached.LocallyVerified.Count+files.Count).Append('/').Append(index.Candidates.Count)
                .Append(" candidati eleggibili. Questo non prova invio o analisi esterna.\n");
            if (attached.PreviousPacketSha256 is { } previous) text.Append("SHA-256 pacchetto locale precedente: ").Append(previous).Append('\n');
        }
        if (batch.PlannedRequests is not null) text.Append(PlanManifest(batch,files));
        text.Append("Manifest (righe, byte, Git blob SHA-1; non firma indipendente):\n");
        foreach(var file in files)
            text.Append(file.Request.Path).Append(" · righe 1-").Append(FileLines(file.Text).Length)
                .Append(" · byte ").Append(file.Bytes).Append(" · ").Append(file.BlobSha).Append('\n');
        text.Append("\nEsamina soltanto i file riportati. Non dichiarare una copertura completa del repository. ")
            .Append("Per ogni osservazione cita percorso esatto, intervallo L1-Ln e breve testo esatto; ")
            .Append("i risultati del modello restano da verificare. Nessuna modifica automatica.\n");
        foreach(var file in files) {
            // Keep the existing verified per-file header. Number every line
            // for citation; normalize only displayed line terminators to LF.
            var packet=NexusGitHubFile.Packet(file);
            text.Append("\n--- File selezionato ---\n").Append(packet.AsSpan(0,packet.Length-file.Text.Length))
                .Append("Righe numerate (terminatori normalizzati nel testo; byte e hash del file originale sopra):\n");
            var lines=FileLines(file.Text);
            for(int i=0;i<lines.Length;i++) text.Append('L').Append(i+1).Append(": ").Append(lines[i]).Append('\n');
        }
        return text.ToString();
    }
    internal FileBatchPreview? PrepareFileBatchPreview(IReadOnlyCollection<int> live) {
        if (CurrentFileBatch(live) is not { } batch || batch.Files.Count==0) return null;
        var packet=FileBatchPacket(batch,batch.Files);
        var bytes=AuditUtf8.GetByteCount(packet);
        if (bytes>MaxFileBatchPacketBytes) return null;
        return new(batch.Recipient,batch.Repository,batch.Commit,batch.Files.Count,bytes,packet,batch.Identity);
    }
    // Call only from the user's explicit copy confirmation, after displaying
    // the whole immutable packet. The caller performs one Clipboard.SetText.
    internal string? ConfirmFileBatchCopy(FileBatchPreview? preview,bool ownerConfirmedCopy,IReadOnlyCollection<int> live) =>
        ownerConfirmedCopy && preview is not null && PrepareFileBatchPreview(live)==preview?preview.Packet:null;

    // Host UI observations only. Record after actual Clipboard.SetText
    // returns successfully. Neither this nor owner declaration verifies delivery.
    internal sealed record IndexedBatchDeliveryState(bool ClipboardWritten,bool OwnerDeclaredSubmitted);
    internal IndexedBatchDeliveryState? GetIndexedBatchDeliveryState(FileBatchPreview? preview,IReadOnlyCollection<int> live) =>
        preview is not null && PrepareFileBatchPreview(live)==preview &&
        CurrentFileBatch(live) is { RepositoryIndex:{ } } batch ?
        new(batch.ClipboardWritten,batch.OwnerDeclaredSubmitted):null;
    internal bool RecordIndexedBatchClipboardSuccess(FileBatchPreview? preview,IReadOnlyCollection<int> live) {
        if (GetIndexedBatchDeliveryState(preview,live) is null || CurrentFileBatch(live) is not { } batch) return false;
        batch.ClipboardWritten=true;return true;
    }
    internal bool RecordIndexedBatchOwnerDeclaration(FileBatchPreview? preview,bool explicitOwnerDeclaration,
        IReadOnlyCollection<int> live) {
        if (!explicitOwnerDeclaration || GetIndexedBatchDeliveryState(preview,live) is not { ClipboardWritten:true } ||
            CurrentFileBatch(live) is not { } batch) return false;
        batch.OwnerDeclaredSubmitted=true;return true;
    }

    // Explicit local continuation only. Retain safe metadata paths and exact
    // preview digest, never file content, the clipboard or delivery claims.
    internal bool FinishIndexedFileBatchLocally(FileBatchPreview? preview,bool ownerConfirmedLocal,
        IReadOnlyCollection<int> live) {
        if (!ownerConfirmedLocal || preview is null || PrepareFileBatchPreview(live)!=preview ||
            CurrentFileBatch(live) is not { RepositoryIndex:{ } attached } batch ||
            batch.Files.Any(file=>attached.LocallyVerified.Contains(file.Request.Path)) ||
            attached.LocallyVerified.Count+batch.Files.Count>attached.Inventory.Candidates.Count ||
            attached.LocallyVerified.Count+batch.Files.Count>NexusGitHubTreeIndex.MaxRows) return false;
        foreach (var file in batch.Files) attached.LocallyVerified.Add(file.Request.Path);
        attached.FinishedBatches++;
        if (batch.ClipboardWritten) attached.ClipboardCompletedBatches++;
        if (batch.OwnerDeclaredSubmitted) attached.OwnerDeclaredCompletedBatches++;
        attached.PreviousPacketSha256=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(AuditUtf8.GetBytes(preview.Packet))).ToLowerInvariant();
        _fileBatch=null;_issuedPlanSelection=null;
        return true;
    }

    // Deterministic owner-side lookup, not verification of a model claim.
    // Exact path and inclusive original line range must occur in this preview.
    internal string? FileBatchCitation(FileBatchPreview? preview,string path,int firstLine,int lastLine,
        IReadOnlyCollection<int> live) {
        if (preview is null || PrepareFileBatchPreview(live)!=preview || CurrentFileBatch(live) is not { } batch ||
            firstLine<1 || lastLine<firstLine) return null;
        var file=batch.Files.SingleOrDefault(item=>item.Request.Path==path);
        if (file is null) return null;
        var lines=FileLines(file.Text);
        if (lastLine>lines.Length) return null;
        return string.Join("\n",lines[(firstLine-1)..lastLine]);
    }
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
        if ((_fileBatch is { } batch && !_participants.Contains(batch.Recipient)) ||
            (_attachedRepositoryIndex is { } index && !_participants.Contains(index.Ticket.Recipient))) ClearFileBatch();
        if (_issuedRepositoryIndex is { } ticket &&
            (!_participants.Contains(ticket.Source) || !_participants.Contains(ticket.Recipient))) _issuedRepositoryIndex=null;
        foreach (var key in _aliases.Keys.Where(id => !_participants.Contains(id)).ToArray()) _aliases.Remove(key);
        foreach (var key in _customLabels.Keys.Where(id => !_participants.Contains(id)).ToArray()) _customLabels.Remove(key);
        _intents.RemoveWhere(i => !_participants.Contains(i.Participant));
    }
    internal void Clear()
    {
        _participants.Clear(); _aliases.Clear(); _customLabels.Clear(); _messages.Clear(); _intents.Clear(); _audit = null; ClearFileBatch(); _revision++;
    }
    internal Alias Label(int id) => _aliases.GetValueOrDefault(id, Alias.None);
    internal bool SetLabel(int id, Alias label, IReadOnlyCollection<int> live)
    {
        if (!Enum.IsDefined(label) || !Participants(live).Contains(id)) return false;
        _customLabels.Remove(id);
        if (label == Alias.None) _aliases.Remove(id); else _aliases[id] = label;
        if (_fileBatch?.Recipient==id || _attachedRepositoryIndex?.Ticket.Recipient==id) ClearFileBatch();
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
        if (_fileBatch?.Recipient==id || _attachedRepositoryIndex?.Ticket.Recipient==id) ClearFileBatch();
        _audit = null;
        _revision++;
        return true;
    }
    internal IReadOnlyList<Message> Messages => _messages.ToArray();
    internal void ClearMessages() { _messages.Clear(); _audit = null; ClearFileBatch(); _revision++; }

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
        if (!_intents.SetEquals(next)) { _audit = null; _fileIntentEpoch = new(); ClearFileBatch(); }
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
            { _audit = null; _fileIntentEpoch = new(); ClearFileBatch(); }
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
