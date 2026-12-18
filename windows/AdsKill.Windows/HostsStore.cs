using System.Diagnostics;

namespace AdsKill.Windows;

public readonly record struct ChangeResult(bool Changed, string BackupPath, string? DnsWarning);

/// <summary>
/// Edits only Ads Kill's marked HOSTS block, with a byte-for-byte backup and
/// atomic replacement. UAC elevation is required, never silently bypassed.
/// </summary>
public static class HostsStore
{
    public static string HostsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.System),
        "drivers", "etc", "hosts");

    public static string BackupDirectory => Path.Combine(
        Path.GetDirectoryName(HostsPath)!, "AdsKill-backups");

    public static bool IsProtected() =>
        HostsSections.IsEnabled(HostsSections.Decode(File.ReadAllBytes(HostsPath)));

    public static ChangeResult SetProtected(bool enable) =>
        SetProtectedCore(HostsPath, BackupDirectory, enable, File.Replace, FlushDnsWarning);

    // Tests exercise this boundary on fixture paths only. The elevated entry point
    // calls SetProtected, whose two filesystem locations are fixed system paths.
    internal static ChangeResult SetProtectedCore(string path, string backupDirectory, bool enable,
        Action<string, string, string?, bool> replace, Func<string?> flushDns)
    {
        if ((File.GetAttributes(Path.GetDirectoryName(path)!) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Unexpected HOSTS directory link.");
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Unexpected HOSTS link.");
        var previous = HostsSections.Decode(File.ReadAllBytes(path));
        var next = enable ? HostsSections.Enable(previous) : HostsSections.Disable(previous);
        if (next == previous) return new ChangeResult(false, "", null);

        Directory.CreateDirectory(backupDirectory);
        if ((File.GetAttributes(backupDirectory) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Unexpected backup directory link.");
        var backup = Path.Combine(backupDirectory,
            $"hosts-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.bak");
        File.Copy(path, backup, overwrite: false);

        var staging = path + ".adskill-" + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(staging, HostsSections.Encode(next));
            replace(staging, path, null, true);
        }
        finally
        {
            try { if (File.Exists(staging)) File.Delete(staging); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        return new ChangeResult(true, backup, flushDns());
    }

    private static string? FlushDnsWarning()
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.System),
                    "ipconfig.exe"),
                Arguments = "/flushdns",
                UseShellExecute = false,
                CreateNoWindow = true
            });
            if (proc == null || !proc.WaitForExit(6000) || proc.ExitCode != 0)
                return "Cache DNS non aggiornata. Riavvia il browser se necessario.";
            return null;
        }
        catch (Exception ex)
        {
            return "Cache DNS non aggiornata: " + ex.Message;
        }
    }
}
