namespace AdsKill.Windows;

internal static class WindowsAppData
{
    internal static string PathFor(string entry)
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.DoNotVerify);
        if (!Path.IsPathFullyQualified(local)) {
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile,
                Environment.SpecialFolderOption.DoNotVerify);
            if (!Path.IsPathFullyQualified(profile) || !Directory.Exists(profile))
                throw new IOException("Profilo Windows non disponibile.");
            local = Path.Combine(profile, "AppData", "Local");
        }
        // Never allow an empty known-folder value to turn profile storage into a CWD path.
        return Path.Combine(local, "AdsKill", entry);
    }
}
