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

    // The UI timer polls IsProtected every second; re-reading and decoding a
    // potentially multi-MB HOSTS file each tick is wasted I/O on the UI thread.
    // Cache the last result keyed by (path, LastWriteTimeUtc, Length) and only
    // re-read when that metadata changes. The elevated child that writes HOSTS
    // is a separate process, so this process detects its writes through the
    // metadata change (enabling/disabling changes the length); SetProtectedCore
    // also invalidates explicitly for same-process callers. Known trade-off of
    // any metadata cache: an external edit preserving both length and mtime,
    // or a permission change alone, is not noticed until the metadata moves.
    private static readonly object ProtectedCacheGate = new();
    private static string? _protectedCachePath;
    private static DateTime _protectedCacheWriteUtc;
    private static long _protectedCacheLength;
    private static bool _protectedCacheResult;
    private static bool _protectedCacheValid;

    public static bool IsProtected() => IsProtectedCore(HostsPath);

    // Tests exercise this boundary on fixture paths only, like SetProtectedCore.
    internal static bool IsProtectedCore(string path)
    {
        // Hold the gate across stat+read+store: reads happen only on a cache
        // miss, and this keeps a concurrent invalidation from being overwritten
        // by a result read before the write it invalidated for.
        lock (ProtectedCacheGate)
        {
            try
            {
                var info = new FileInfo(path);
                // Stat before reading: if the file changes mid-read, the stored
                // metadata is the older one, so the next poll misses and
                // re-reads instead of serving the new content under new metadata.
                // A missing/inaccessible file falls through to ReadAllBytes so
                // the caller sees the same exception as before the cache
                // (RefreshState shows it; the elevated child maps it to exit 4).
                if (info.Exists)
                {
                    var writeUtc = info.LastWriteTimeUtc;
                    var length = info.Length;
                    if (_protectedCacheValid
                        && string.Equals(_protectedCachePath, path, StringComparison.OrdinalIgnoreCase)
                        && _protectedCacheWriteUtc == writeUtc
                        && _protectedCacheLength == length)
                        return _protectedCacheResult;
                    var result = HostsSections.IsEnabled(
                        HostsSections.Decode(File.ReadAllBytes(path)));
                    _protectedCachePath = path;
                    _protectedCacheWriteUtc = writeUtc;
                    _protectedCacheLength = length;
                    _protectedCacheResult = result;
                    _protectedCacheValid = true;
                    return result;
                }
                return HostsSections.IsEnabled(
                    HostsSections.Decode(File.ReadAllBytes(path)));
            }
            catch
            {
                // Never serve a stale result after a failed re-read, and never
                // cache the failure: the next poll retries and throws again.
                if (string.Equals(_protectedCachePath, path, StringComparison.OrdinalIgnoreCase))
                    _protectedCacheValid = false;
                throw;
            }
        }
    }

    private static void InvalidateProtectedCache(string path)
    {
        lock (ProtectedCacheGate)
        {
            if (string.Equals(_protectedCachePath, path, StringComparison.OrdinalIgnoreCase))
                _protectedCacheValid = false;
        }
    }

    public static ChangeResult SetProtected(bool enable) =>
        SetProtectedCore(HostsPath, BackupDirectory, enable, File.Replace, FlushDnsWarning);

    // Tests exercise this boundary on fixture paths only. The elevated entry point
    // calls SetProtected, whose two filesystem locations are fixed system paths.
    internal static ChangeResult SetProtectedCore(string path, string backupDirectory, bool enable,
        Action<string, string, string?, bool> replace, Func<string?> flushDns)
    {
        try
        {
            return SetProtectedCoreInner(path, backupDirectory, enable, replace, flushDns);
        }
        finally
        {
            // Invalidate even on no-change/failure: a failed replace may still
            // have touched the file, and re-reading once is cheaper than
            // serving a stale protection state.
            InvalidateProtectedCache(path);
        }
    }

    private static ChangeResult SetProtectedCoreInner(string path, string backupDirectory, bool enable,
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
            // Best-effort staging cleanup: a leftover .tmp next to HOSTS is
            // harmless, and a cleanup failure must not mask the replace
            // result (or its exception) from the finally block.
            try { if (File.Exists(staging)) File.Delete(staging); }
            catch (IOException ex) { Debug.WriteLine("HOSTS staging cleanup: " + ex.Message); }
            catch (UnauthorizedAccessException ex) { Debug.WriteLine("HOSTS staging cleanup: " + ex.Message); }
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
