namespace AdsKill.Windows;

// Browser-assigned serial plus actual in-memory document container and
// origin epoch. No URL, page content or provider account identity is stored.
internal sealed record NexusSharedAuditRecipient(int Serial,object Instance,object OriginEpoch)
{
    internal bool Matches(NexusSharedAuditRecipient? current)=>current is not null&&
        Serial==current.Serial&&ReferenceEquals(Instance,current.Instance)&&ReferenceEquals(OriginEpoch,current.OriginEpoch);
}

// Transfer an already reviewed immutable local archive from the modal
// verifier into one browser-owned case window. For a native inventory the
// exact live anchor remains a revocable prerequisite. No transport authority.
internal sealed class NexusSharedAuditSession
{
    internal NexusLocalContextArchive Archive { get; }
    private readonly Func<NexusLocalContextArchive.Identity?>? _nativeCurrent;
    private bool _revoked, _opened;

    private NexusSharedAuditSession(NexusLocalContextArchive archive,
        Func<NexusLocalContextArchive.Identity?>? nativeCurrent)
    {
        Archive=archive;
        _nativeCurrent=nativeCurrent;
    }

    internal static NexusSharedAuditSession? Create(NexusLocalContextArchive archive,
        bool ownerConfirmed,Func<NexusLocalContextArchive.Identity?>? nativeCurrent)
    {
        if(!ownerConfirmed || archive.NativeTreeAnchor!=(nativeCurrent is not null))return null;
        var session=new NexusSharedAuditSession(archive,nativeCurrent);
        return session.Current()?session:null;
    }

    internal bool Current() {
        if(_revoked)return false;
        try {
            if(_nativeCurrent is null||_nativeCurrent()==Archive.Snapshot)return true;
        } catch { }
        Revoke();return false;
    }

    internal bool TryOpen() {
        if(_opened||!Current())return false;
        _opened=true;return true;
    }

    internal void Revoke()=>_revoked=true;
}
