using System.Diagnostics;

namespace AdsKill.Windows;

// Temporary, manual handoff only. Never accept a URL, query, user data or account token.
internal static class NexusGeminiSystemBrowser
{
    internal enum Result { Requested, Elevated, Unavailable }

    internal static ProcessStartInfo? CreateLaunch(bool elevated) =>
        elevated ? null : new ProcessStartInfo {
            FileName = "https://gemini.google.com/",
            UseShellExecute = true
        };

    // Called only by the explicit native Nexus button. No renderer callback.
    internal static Result Open()
    {
        if (!OperatingSystem.IsWindows()) return Result.Unavailable;
        try {
            var launch = CreateLaunch(HostsElevation.IsElevated());
            if (launch is null) return Result.Elevated;
            using var process = Process.Start(launch);
            // The OS may reuse an existing browser process. A request is not proof of sign-in.
            return Result.Requested;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException
                or System.Security.SecurityException or UnauthorizedAccessException or PlatformNotSupportedException) {
            return Result.Unavailable;
        }
    }
}
