using System.Diagnostics;

namespace AdsKill.Windows;

// All current bookmark writers use this one profile-scoped file lock. It spans
// TXT + revision/name sidecar + progress consent changes, but never a UI dialog.
// A snapshot is an explicit bookmark generation, not merely a reusable URL.
internal sealed class FavoriteCatalog(string favoritesPath,string labelsDirectory,string progressPath)
{
    internal sealed record Snapshot(string Original,string Revision,string? Name);
    internal enum Result { Saved, Removed, Stale, Invalid }
    internal enum ProgressAction { Enable, Disable, Reset }
    private SavedSites Sites=>new(favoritesPath);
    private BookmarkNames Names=>new(labelsDirectory);
    private FavoriteProgress.Store Progress=>new(favoritesPath,progressPath);
    private FileStream Lock()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(favoritesPath)!);
        var clock=Stopwatch.StartNew();
        while(true) {
            try {return new FileStream(favoritesPath+".catalog.lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);}
            catch(IOException) when(clock.ElapsedMilliseconds<2500){Thread.Sleep(20);}
        }
    }
    private bool ExistsLocked(string original)=>Sites.Read().Contains(original,StringComparer.Ordinal);
    private Snapshot SnapshotLocked(string original)
    {
        var names=Names;
        string revision=names.EnsureRevisionLocked(original);
        string? title=null;
        try {title=names.ReadNameLocked(original);}catch(IOException){}catch(UnauthorizedAccessException){}
        return new(original,revision,title);
    }
    private bool MatchesLocked(Snapshot snapshot)=>ExistsLocked(snapshot.Original)&&
        Names.ReadRevisionLocked(snapshot.Original)==snapshot.Revision;

    internal IReadOnlyList<Snapshot> ReadEntries()
    {
        using var hold=Lock();
        return Sites.Read().Select(SnapshotLocked).ToArray();
    }
    internal IReadOnlyList<(string Original,string? Name)> HomeEntries()
    {
        using var hold=Lock();
        return Sites.Read().Where(page=>SavedSites.Page(page)==page).Take(6).Select(page=>{
            string? name=null;try{name=Names.ReadNameLocked(page);}catch(IOException){}catch(UnauthorizedAccessException){}
            return (page,name);
        }).ToArray();
    }
    internal Snapshot? Observe(string original)
    {
        using var hold=Lock();
        return ExistsLocked(original)?SnapshotLocked(original):null;
    }
    internal (string Original,Snapshot? Saved,bool Ambiguous) Resolve(string page)
    {
        using var hold=Lock();
        string original=page;bool ambiguous=false;
        try {
            var match=Progress.ResolveAnchor(page);
            original=match.Original??page;
            ambiguous=match.Kind==FavoriteProgress.Store.AnchorKind.Ambiguous;
        }catch(IOException){}catch(UnauthorizedAccessException){}
        var saved=ExistsLocked(original)?SnapshotLocked(original):null;
        return (original,saved,ambiguous&&saved is null);
    }
    internal string? ReadName(string original)
    {
        using var hold=Lock();
        return ExistsLocked(original)?Names.ReadNameLocked(original):null;
    }
    internal bool IsCurrent(Snapshot snapshot)
    {
        using var hold=Lock();return MatchesLocked(snapshot);
    }
    internal bool IsAbsent(string original)
    {
        using var hold=Lock();return !ExistsLocked(original);
    }
    internal Result SaveOrRename(string original,Snapshot? expected,string rawName)
    {
        var title=BookmarkNames.Normalize(rawName);
        if(title is null||SavedSites.Page(original)!=original)return Result.Invalid;
        using var hold=Lock();
        var sites=Sites;var names=Names;
        if(ExistsLocked(original)){
            if(expected is null||expected.Original!=original||!MatchesLocked(expected))return Result.Stale;
            names.NewRevisionLocked(original);names.SetNameLocked(original,title);return Result.Saved;
        }
        if(expected is not null)return Result.Stale;
        // Stage fresh metadata before publishing the TXT entry. Interrupted
        // transactions can leave only invisible orphan metadata; a later add
        // always clears it first and creates a different revision.
        names.ClearLocked(original);Progress.Disable(original);
        names.NewRevisionLocked(original);names.SetNameLocked(original,title);
        if(sites.Save(original))return Result.Saved;
        names.ClearLocked(original);return Result.Invalid;
    }
    internal Result Remove(Snapshot expected)
    {
        using var hold=Lock();
        if(!MatchesLocked(expected))return Result.Stale;
        // Revoke the progress grant and name/revision before deletion. Another
        // current process cannot add or rename until the complete operation ends.
        Progress.Disable(expected.Original);Names.ClearLocked(expected.Original);
        return Sites.Remove(expected.Original)?Result.Removed:Result.Stale;
    }
    internal bool TryProgress(Snapshot expected,out FavoriteProgress.Entry? point)
    {
        using var hold=Lock();point=null;
        if(!MatchesLocked(expected))return false;
        point=Progress.Get(expected.Original);return true;
    }
    // The local bookmark and the opted-in series grant must both still be
    // current, and the same exact anchor must still resolve for this address.
    // Store.MarkAddress checks the grant revision again inside its own lock.
    internal bool MarkAddress(Snapshot expected,FavoriteProgress.Entry expectedPoint,string page,out FavoriteProgress.Entry? next)
    {
        using var hold=Lock();next=null;
        if(!MatchesLocked(expected)||expectedPoint.Original!=expected.Original||
            !FavoriteProgress.NextWholeChapterRoute(expectedPoint.Last,page))return false;
        var progress=Progress;
        if(progress.AnchorFor(page)!=expected.Original||progress.Get(expected.Original)!=expectedPoint)return false;
        next=progress.MarkAddress(expectedPoint,page);return next is not null;
    }
    internal bool ChangeProgress(Snapshot expected,FavoriteProgress.Entry? expectedPoint,
        ProgressAction action,out FavoriteProgress.Entry? next)
    {
        using var hold=Lock();next=null;
        if(!MatchesLocked(expected)||!FavoriteProgress.Supported(expected.Original))return false;
        var progress=Progress;
        if(progress.Get(expected.Original)!=expectedPoint)return false;
        switch(action) {
            case ProgressAction.Enable when expectedPoint is null:
                next=progress.Enable(expected.Original);return next is not null;
            case ProgressAction.Disable when expectedPoint is not null:
                progress.Disable(expected.Original);return true;
            case ProgressAction.Reset when expectedPoint is not null:
                next=progress.Reset(expected.Original);return next is not null;
            default:return false;
        }
    }
}
