namespace AdsKill.Windows;

internal static class WindowsAppData
{
    internal static string PathFor(string entry)
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile,
            Environment.SpecialFolderOption.DoNotVerify);
        if (!Path.IsPathFullyQualified(profile) || !Directory.Exists(profile))
            throw new IOException("Profilo Windows non disponibile.");

        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(profile))
            + Path.DirectorySeparatorChar;
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.DoNotVerify);
        // Robot/secondary logons can have an incomplete shell context. Never use
        // another profile's LocalAppData, or let an empty value target CWD.
        if (!Path.IsPathFullyQualified(local)
            || !Path.GetFullPath(local).StartsWith(root, StringComparison.OrdinalIgnoreCase))
            local = Path.Combine(profile, "AppData", "Local");

        return Path.Combine(local, "AdsKill", entry);
    }
}
