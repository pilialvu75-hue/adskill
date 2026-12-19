using System.Diagnostics;
using System.Security.Principal;

namespace AdsKill.Windows;

internal enum HostsCommand { Enable, Disable, Reward }

internal static class HostsElevation
{
    internal static HostsCommand? Parse(string[] args) =>
        args.Length == 1 ? args[0] switch {
            "--hosts-enable" => HostsCommand.Enable,
            "--hosts-disable" => HostsCommand.Disable,
            "--hosts-reward-60" => HostsCommand.Reward,
            _ => null
        } : null;

    internal static bool IsElevated()
    {
        using var id = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }

    internal static int ExecuteChild(string[] args)
    {
        var command = Parse(args);
        if (command is null || !IsElevated()) return 2;
        try {
            // Fixed destination only; never consume paths, URLs or content from the caller.
            if (command == HostsCommand.Reward) {
                if (!HostsStore.IsProtected()) return 4;
                HostsStore.SetProtected(false);
                ChangeResult restore = default;
                try { Thread.Sleep(TimeSpan.FromSeconds(60)); }
                finally { restore = HostsStore.SetProtected(true); }
                return restore.DnsWarning is null ? 0 : 3;
            }
            return HostsStore.SetProtected(command == HostsCommand.Enable).DnsWarning is null ? 0 : 3;
        } catch { return 4; }
    }

    internal static async Task<int> ApplyAsync(HostsCommand command)
    {
        string exe = Environment.ProcessPath ?? throw new InvalidOperationException();
        if (!Path.IsPathFullyQualified(exe) || exe.StartsWith(@"\\", StringComparison.Ordinal)
                || !string.Equals(Path.GetFileName(exe), "AdsKill.Windows.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Avvia l'eseguibile ADS Kill Windows installato.");
        using var p = Process.Start(new ProcessStartInfo {
            FileName = exe,
            UseShellExecute = true,
            Verb = "runas",
            WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System),
            Arguments = command switch {
                HostsCommand.Enable => "--hosts-enable",
                HostsCommand.Disable => "--hosts-disable",
                HostsCommand.Reward => "--hosts-reward-60",
                _ => throw new ArgumentOutOfRangeException(nameof(command))
            }
        }) ?? throw new InvalidOperationException();
        await p.WaitForExitAsync();
        return p.ExitCode;
    }
}
