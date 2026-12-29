using Microsoft.Web.WebView2.Core;

namespace AdsKill.Windows;

// The UI sees only an attached local summary. No raw metadata response,
// credentials, native environment or automatic transfer crosses this boundary.
internal sealed record NexusInventorySource(int Tab,Func<bool> Current,
    Func<NexusGroup.RepositoryIndexTicket,bool,CancellationToken,Action<NexusGitHubTreeNativeRunner.Notice>,Action<NexusInventoryObservation.Progress>,Task<NexusGroup.RepositoryIndexSummary?>> ReadAndAttach,
    NexusInventoryHint? Hint=null);

// Shared by the normal product BrowserTab boundary and the closed native QA.
// The caller owns the external token until receipt consumption finishes.
internal static class NexusInventorySession
{
    private static bool SourceCurrent(Func<bool> sourceCurrent,CancellationToken revoked) {
        try {
            return revoked.CanBeCanceled&&!revoked.IsCancellationRequested&&
                sourceCurrent()&&!revoked.IsCancellationRequested;
        } catch {return false;}
    }
    internal static bool Current(NexusGroup group,NexusGroup.RepositoryIndexTicket ticket,int sourceTab,
        Func<IReadOnlyList<int>> live,Func<bool> sourceCurrent,CancellationToken revoked) {
        try {
            return ticket.Source==sourceTab&&SourceCurrent(sourceCurrent,revoked)&&
                group.RepositoryIndexCurrent(ticket,live())&&SourceCurrent(sourceCurrent,revoked);
        } catch {return false;}
    }
    internal static async Task<NexusGitHubTreeNativeRunner.Outcome?> Read(CoreWebView2Environment env,IntPtr parent,
        NexusGroup group,NexusGroup.RepositoryIndexTicket ticket,int sourceTab,bool ownerConfirmedSystemNetwork,
        Func<IReadOnlyList<int>> live,Func<bool> sourceCurrent,CancellationToken revoked,Action<int>? afterRetired=null,
        Action<NexusGitHubTreeNativeRunner.Notice>? observer=null,Action<NexusInventoryObservation.Progress>? progress=null) {
        bool StillCurrent()=>Current(group,ticket,sourceTab,live,sourceCurrent,revoked);
        if(!ownerConfirmedSystemNetwork||parent==IntPtr.Zero||!StillCurrent())return null;
        // Product caller proves the existing NORMAL system-routed browser
        // environment and explicit public consent. No separate route/transport.
        return await NexusGitHubTreeNativeRunner.Run(env,parent,new(ticket.Repository,ticket.Commit,
            true,false,false,revoked,StillCurrent),afterRetired,ticket,observer,progress);
    }
    internal static NexusGroup.RepositoryIndexSummary? TryAttach(NexusGitHubTreeNativeRunner.Outcome? result,
        NexusGroup group,NexusGroup.RepositoryIndexTicket ticket,int sourceTab,Func<IReadOnlyList<int>> live,
        Func<bool> sourceCurrent,CancellationToken revoked) {
        bool attached=false,delivered=false;
        try {
            if(result is not {Settled:true,RetiredDocuments:3,Receipt:{ } receipt}||
                !receipt.MatchesRevocationToken(revoked)||!Current(group,ticket,sourceTab,live,sourceCurrent,revoked)||
                !group.AttachRepositoryIndex(ticket,receipt,live()))return null;
            attached=true;
            // Receipt consumption retires the pending ticket. Check only the
            // still-current native source and external token after attachment.
            var summary=SourceCurrent(sourceCurrent,revoked)?group.PrepareIndexedInventorySummary(ticket,live()):null;
            if(summary is null||!SourceCurrent(sourceCurrent,revoked))return null;
            delivered=true;return summary;
        } catch {return null;}
        finally {if(attached&&!delivered)group.RollbackRepositoryIndex(ticket);}
    }
}
