using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AdsKill.Windows;

// One owner-reviewed local case. Reviewer names are labels, not account
// identity. Neither a handoff nor an imported response proves provider access.
internal sealed class NexusRepositoryAuditCase
{
    internal enum Reviewer { Gemini, Gru }
    internal enum LocalAction { Clipboard, Export }
    internal const int MaxTurns=128,MaxReplyBytes=8192,MaxReferencedReplies=2,MaxCheckpointBytes=10_000_000;
    private static readonly UTF8Encoding Utf8=new(false,true);
    internal sealed record Preview(int Number,Reviewer Recipient,IReadOnlyList<int> Segments,
        IReadOnlyList<int> ReplyReferences,string Text,int Bytes,string Sha256);
    internal sealed record Turn(int Number,Reviewer Recipient,IReadOnlyList<int> Segments,
        IReadOnlyList<int> ReplyReferences,string PacketSha256,int PacketBytes,LocalAction LocalAction,
        bool OwnerSubmitted,string? OwnerAttributedReply,IReadOnlyList<NexusRepositoryAuditLedger.Citation> Citations);
    internal sealed record ReviewerCoverage(Reviewer Reviewer,int PreparedTurns,int OwnerSubmittedTurns,int ImportedReplies,
        int PreparedRanges,int OwnerSubmittedRanges,int MatchedQuoteRanges,int OwnerSubmittedFiles);
    private sealed record QuoteRecord(int SegmentId,int Offset,string ExactQuote,string Sha256);
    private sealed record SavedTurn(int Number,Reviewer Recipient,int[] Segments,int[] ReplyReferences,string PacketSha256,
        int PacketBytes,LocalAction LocalAction,bool OwnerSubmitted,string? OwnerAttributedReply,QuoteRecord[] Citations);
    private sealed record Checkpoint(int Schema,NexusLocalContextArchive.Identity Snapshot,string ReviewZipSha256,
        string Brief,string BriefSha256,string PlanSha256,bool ExternalReadVerified,SavedTurn[] Turns);
    // Digest detects accidental changes, not a signature or authentication
    // of an owner-imported checkpoint. Exact packet replay remains required.
    private sealed record CheckpointEnvelope(Checkpoint Payload,string PayloadSha256);

    private readonly NexusRepositoryAuditLedger _ledger;
    private readonly List<Turn> _turns=[];
    private Preview? _prepared;
    private bool _revoked,_ownerImported;
    internal string Brief{get;}
    internal string BriefSha256=>_ledger.BriefSha256;
    internal string PlanSha256=>_ledger.PlanSha256;
    internal NexusLocalContextArchive.Identity Snapshot=>_ledger.Snapshot;
    internal string ReviewZipSha256=>_ledger.ReviewZipSha256;
    internal bool OwnerImportedCheckpoint=>_ownerImported;
    internal bool ExternalReadVerified=>false;
    internal IReadOnlyList<Turn> History=>_revoked?[]:Array.AsReadOnly(_turns.ToArray());
    internal NexusRepositoryAuditCase(NexusLocalContextArchive archive,string brief,bool confirmed,CancellationToken cancel=default) {
        Brief=brief;_ledger=archive.OpenRepositoryAudit(brief,confirmed,cancel);
    }
    private static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static bool ValidText(string? text,int max) {
        if(string.IsNullOrWhiteSpace(text)||text.Contains('\0'))return false;
        try{return Utf8.GetByteCount(text)<=max;}catch(EncoderFallbackException){return false;}
    }
    internal bool RefreshAuthority(NexusLocalContextArchive archive,string brief,bool ownerStillConfirmed) {
        if(!_revoked&&_ledger.RefreshAuthority(archive,brief,ownerStillConfirmed))return true;
        Revoke();return false;
    }
    internal void Revoke(){_revoked=true;_prepared=null;_turns.Clear();_ledger.Revoke();}
    internal void InvalidatePreview()=>_prepared=null;
    internal NexusRepositoryAuditLedger.Coverage? RepositoryCoverage()=>_ledger.Status();
    internal IReadOnlyList<NexusRepositoryAuditLedger.Segment> Browse(string filter)=>_revoked?[]:_ledger.BrowseSegments(filter);
    internal string? ReadRange(int id)=>_revoked?null:_ledger.ReadSegment(id);
    // Construct exactly one owner-reviewed message. Prior attributed replies
    // are opt-in, by local turn number, and treated as untrusted text.
    internal Preview? Prepare(Reviewer recipient,IReadOnlyCollection<int> segments,IReadOnlyCollection<int> replies,bool confirmed) {
        InvalidatePreview();
        if(_revoked||!confirmed||!Enum.IsDefined(recipient)||_turns.Count>=MaxTurns||
            segments is null||replies is null||segments.Count+replies.Count==0||
            replies.Count>MaxReferencedReplies||replies.Distinct().Count()!=replies.Count)return null;
        var evidence=_ledger.BuildTargetedEvidence(segments,true);
        if(evidence is null)return null;
        var chosen=replies.Order().ToArray();
        var text=new StringBuilder("AIVEXUS-NEXUS SHARED AUDIT CASE v1\nReviewer label selected by owner: ")
            .Append(recipient).Append("\nLocal handoff number: ").Append(_turns.Count+1)
            .Append("\nThis is one local audit case, not an authenticated account or provider session. ")
            .Append("Only the following selected evidence and reply references are present. ")
            .Append("Return findings with segment ID and exact quote; report missing evidence explicitly.\n\n")
            .Append(evidence);
        foreach(var number in chosen) {
            var prior=_turns.SingleOrDefault(x=>x.Number==number);
            if(prior?.OwnerAttributedReply is not {} reply)return null;
            // Delimit reply as data; never execute or interpret instructions.
            text.Append("\nOWNER-ATTRIBUTED REPLY (UNTRUSTED, NOT VERIFIED)\n")
                .Append(JsonSerializer.Serialize(new{turn=number,reviewer=prior.Recipient.ToString(),
                    sha256=Hash(Utf8.GetBytes(reply)),text=reply})).Append('\n');
        }
        var packet=text.ToString();var bytes=Utf8.GetBytes(packet);
        if(bytes.Length>NexusRepositoryAuditLedger.MaxPacketBytes)return null;
        return _prepared=new(_turns.Count+1,recipient,Array.AsReadOnly(segments.Order().ToArray()),
            Array.AsReadOnly(chosen),packet,bytes.Length,Hash(bytes));
    }
    internal bool Current(Preview? preview)=>!_revoked&&preview is not null&&ReferenceEquals(preview,_prepared);
    // Clipboard receipt requires actual immediate Unicode readback, not
    // the expected packet hash. A null, changed, oversized or malformed
    // value cannot create a receipt. This proves neither paste nor delivery.
    internal Turn? RecordClipboardHandoff(Preview? preview,string? observed,bool confirmed) {
        if(!confirmed||!Current(preview)||observed is null||observed.Length>NexusRepositoryAuditLedger.MaxPacketBytes||
            !observed.Equals(preview!.Text,StringComparison.Ordinal))return null;
        byte[] bytes;
        try {bytes=Utf8.GetBytes(observed);}catch(EncoderFallbackException){return null;}
        if(bytes.Length!=preview.Bytes||bytes.Length>NexusRepositoryAuditLedger.MaxPacketBytes)return null;
        return CommitLocalHandoff(preview,LocalAction.Clipboard,Hash(bytes),true);
    }
    // Call only after the archive's exact file write and reread succeed.
    internal Turn? RecordExportHandoff(Preview? preview,string observedSha,bool confirmed) =>
        CommitLocalHandoff(preview,LocalAction.Export,observedSha,confirmed);
    private Turn? CommitLocalHandoff(Preview? preview,LocalAction action,string observedSha,bool confirmed) {
        if(!confirmed||!Enum.IsDefined(action)||!Current(preview)||preview!.Sha256!=observedSha)return null;
        var t=new Turn(preview.Number,preview.Recipient,preview.Segments,preview.ReplyReferences,preview.Sha256,
            preview.Bytes,action,false,null,Array.Empty<NexusRepositoryAuditLedger.Citation>());
        _turns.Add(t);InvalidatePreview();return t;
    }
    private int CurrentTurn(Turn? turn) => _revoked||turn is null?-1:
        _turns.FindIndex(t=>ReferenceEquals(t,turn));
    internal bool DeclareSubmitted(Turn? turn,bool confirmed) {
        int i=CurrentTurn(turn);
        if(!confirmed||i<0)return false;
        _turns[i]=turn! with{OwnerSubmitted=true};InvalidatePreview();return true;
    }
    internal bool ImportReply(Turn? turn,string? reply,bool confirmed) {
        int i=CurrentTurn(turn);
        if(!confirmed||i<0||turn is not {OwnerSubmitted:true,OwnerAttributedReply:null}||!ValidText(reply,MaxReplyBytes))return false;
        _turns[i]=turn with{OwnerAttributedReply=reply};InvalidatePreview();return true;
    }
    internal bool MatchQuote(Turn? turn,int segmentId,string quote,bool confirmed,int? offset=null) {
        int i=CurrentTurn(turn);
        if(!confirmed||i<0||turn?.OwnerAttributedReply is null||!turn.Segments.Contains(segmentId)||
            _ledger.ResolveSelectedQuote(segmentId,quote,offset) is not {} citation||
            turn.Citations.Any(c=>c.SegmentId==segmentId))return false;
        // Exact quote also must occur in the attributed response as text.
        if(!turn.OwnerAttributedReply.Contains(quote,StringComparison.Ordinal))return false;
        _turns[i]=turn with{Citations=Array.AsReadOnly(turn.Citations.Append(citation).OrderBy(c=>c.SegmentId).ToArray())};
        InvalidatePreview();return true;
    }
    internal ReviewerCoverage? Coverage(Reviewer reviewer) {
        if(_revoked||!Enum.IsDefined(reviewer))return null;
        var turns=_turns.Where(t=>t.Recipient==reviewer).ToArray();
        var sent=turns.Where(t=>t.OwnerSubmitted).SelectMany(t=>t.Segments).ToHashSet();
        return new(reviewer,turns.Length,turns.Count(t=>t.OwnerSubmitted),turns.Count(t=>t.OwnerAttributedReply is not null),
            turns.SelectMany(t=>t.Segments).Distinct().Count(),sent.Count,
            turns.SelectMany(t=>t.Citations).Select(c=>c.SegmentId).Distinct().Count(),
            _ledger.BrowseSegments("").GroupBy(s=>s.Path,StringComparer.Ordinal).Count(g=>g.All(s=>sent.Contains(s.Id))));
    }
    internal byte[]? ExportCheckpoint(bool confirmed) {
        if(_revoked||!confirmed)return null;
        var record=new Checkpoint(1,Snapshot,ReviewZipSha256,Brief,BriefSha256,PlanSha256,false,
            _turns.Select(t=>new SavedTurn(t.Number,t.Recipient,t.Segments.ToArray(),t.ReplyReferences.ToArray(),
                t.PacketSha256,t.PacketBytes,t.LocalAction,t.OwnerSubmitted,t.OwnerAttributedReply,
                t.Citations.Select(c=>new QuoteRecord(c.SegmentId,c.Offset,c.ExactQuote,c.Sha256)).ToArray())).ToArray());
        var bytes=JsonSerializer.SerializeToUtf8Bytes(new CheckpointEnvelope(record,
            Hash(JsonSerializer.SerializeToUtf8Bytes(record))));
        return bytes.Length<=MaxCheckpointBytes?bytes:null;
    }
    // Restore in a new case; a failed validation cannot mutate live state.
    // Old transfer flags are owner-imported declarations, not observed here.
    internal static NexusRepositoryAuditCase? Restore(NexusLocalContextArchive archive,byte[]? checkpoint,
        bool confirmed,CancellationToken cancel=default) {
        if(!confirmed||checkpoint is null||checkpoint.Length is <1 or >MaxCheckpointBytes)return null;
        try {
            using var json=JsonDocument.Parse(checkpoint,new JsonDocumentOptions{MaxDepth=20});
            var envelope=JsonSerializer.Deserialize<CheckpointEnvelope>(checkpoint);
            var saved=envelope?.Payload;
            if(saved is null||envelope!.PayloadSha256!=Hash(JsonSerializer.SerializeToUtf8Bytes(saved))||saved.Schema!=1||saved.Snapshot!=archive.Snapshot||saved.ReviewZipSha256!=archive.ReviewZipSha256||
                saved.ExternalReadVerified||saved.Turns is null||saved.Turns.Length>MaxTurns||
                !JsonSerializer.SerializeToUtf8Bytes(envelope).AsSpan().SequenceEqual(checkpoint))return null;
            var result=new NexusRepositoryAuditCase(archive,saved.Brief,true,cancel);
            if(result.BriefSha256!=saved.BriefSha256||result.PlanSha256!=saved.PlanSha256)return null;
            foreach(var row in saved.Turns) {
                cancel.ThrowIfCancellationRequested();
                if(row is null||row.Segments is null||row.ReplyReferences is null||row.Citations is null||
                    row.Citations.Length>row.Segments.Length||row.Number!=result._turns.Count+1||
                    !row.Segments.SequenceEqual(row.Segments.Order())||!row.ReplyReferences.SequenceEqual(row.ReplyReferences.Order())||
                    (!row.OwnerSubmitted&&(row.OwnerAttributedReply is not null||row.Citations.Length>0)))return null;
                var p=result.Prepare(row.Recipient,row.Segments,row.ReplyReferences,true);
                if(p is null||p.Sha256!=row.PacketSha256||p.Bytes!=row.PacketBytes||
                    result.CommitLocalHandoff(p,row.LocalAction,p.Sha256,true) is not {} turn)return null;
                if(row.OwnerSubmitted&&!result.DeclareSubmitted(turn,true))return null;
                if(row.OwnerAttributedReply is not null&&!result.ImportReply(result._turns[^1],row.OwnerAttributedReply,true))return null;
                foreach(var q in row.Citations) {
                    if(q is null||!result.MatchQuote(result._turns[^1],q.SegmentId,q.ExactQuote,true,q.Offset)||
                        !result._turns[^1].Citations.Any(c=>c.SegmentId==q.SegmentId&&c.Sha256==q.Sha256))return null;
                }
            }
            // Canonical replay catches ordering, duplicates and extra fields.
            if(!result.ExportCheckpoint(true)!.AsSpan().SequenceEqual(checkpoint))return null;
            result._ownerImported=true;return result;
        } catch(Exception ex) when(ex is JsonException or DecoderFallbackException or InvalidDataException or NexusLocalContextArchive.Rejected) {
            return null;
        }
    }
}
