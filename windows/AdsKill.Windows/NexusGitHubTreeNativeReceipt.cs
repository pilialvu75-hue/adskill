namespace AdsKill.Windows;

// In-process capability, not a cryptographic signature or proof of browser process drain.
// Only the partial native runner can mint a receipt; pure code cannot promote an Outcome.
internal static partial class NexusGitHubTreeNativeRunner
{
    private static readonly object InventoryReceiptAuthority=new();
    private static bool ScopeStillCurrent(NexusGitHubTreeBrowserPlan.Scope scope,CancellationToken planCancellation) {
        try {
            return scope.Revoked.CanBeCanceled && !planCancellation.IsCancellationRequested &&
                !scope.Revoked.IsCancellationRequested && scope.Current() &&
                !planCancellation.IsCancellationRequested && !scope.Revoked.IsCancellationRequested;
        } catch {return false;}
    }
    private static InventoryReceipt? IssueInventoryReceipt(NexusGroup.RepositoryIndexTicket ticket,
        NexusGitHubTreeIndex.Index inventory,CancellationToken revoked) =>
        revoked.CanBeCanceled && !revoked.IsCancellationRequested ?
            new(InventoryReceiptAuthority,ticket,inventory,revoked) : null;

    internal sealed class InventoryReceipt
    {
        private readonly NexusGroup.RepositoryIndexTicket _ticket;
        private readonly CancellationToken _revoked;
        private NexusGitHubTreeIndex.Index? _inventory;
        internal InventoryReceipt(object issuer,NexusGroup.RepositoryIndexTicket ticket,NexusGitHubTreeIndex.Index inventory,
            CancellationToken revoked)
        {
            if (!ReferenceEquals(issuer,InventoryReceiptAuthority)) throw new InvalidOperationException("Native inventory receipt authority required.");
            _ticket=ticket;_inventory=inventory;_revoked=revoked;
        }
        internal bool IsRevoked=>!_revoked.CanBeCanceled||_revoked.IsCancellationRequested;
        internal bool MatchesRevocationToken(CancellationToken revoked)=>_revoked==revoked;
        internal NexusGitHubTreeIndex.Index? Take(NexusGroup.RepositoryIndexTicket ticket) {
            if(!ReferenceEquals(ticket,_ticket))return null;
            // Even a canceled receipt is consumed once for the exact ticket.
            var inventory=Interlocked.Exchange(ref _inventory,null);
            return IsRevoked?null:inventory;
        }
    }
}
