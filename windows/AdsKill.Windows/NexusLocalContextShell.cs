using System.Diagnostics;

namespace AdsKill.Windows;

// Called only after the explicit TXT action, receipt recheck, and non-elevated
// Windows guard in NexusLocalContextDialog. No browser or provider action.
internal static class NexusLocalContextShell
{
    internal static string RequestOpen(NexusLocalContextArchive.AuditExportReceipt receipt,
            Func<ProcessStartInfo,Process?> start)
    {
        using var process=start(new ProcessStartInfo {
            FileName=receipt.DirectoryPath,UseShellExecute=true
        });
        // Like NexusGeminiSystemBrowser.Open, the shell may reuse an existing
        // process. A null handle neither proves nor refutes a visible opening.
        // Exceptions deliberately propagate to the dialog's existing refusal.
        return "Richiesta apertura al sistema; nessuna conferma di apertura, nessun invio.";
    }
}
