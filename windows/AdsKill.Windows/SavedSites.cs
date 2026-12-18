namespace AdsKill.Windows;

internal sealed class SavedSites(string path)
{
    internal static string? Home(string? value)
    {
        if (value is null || value.Length > 2048 || value.Any(c => char.IsControl(c) || c == '\\')) return null;
        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var u) || u.Scheme != "https"
            || !u.IsDefaultPort || u.UserInfo.Length != 0 || u.Query.Length != 0 || u.Fragment.Length != 0
            || u.HostNameType != UriHostNameType.Dns || !u.IdnHost.Contains('.')) return null;
        var host = u.IdnHost.ToLowerInvariant();
        if (host.EndsWith(".onion", StringComparison.Ordinal) || host.EndsWith(".local", StringComparison.Ordinal)
            || host.EndsWith(".localhost", StringComparison.Ordinal) || host.EndsWith('.')) return null;
        return "https://" + host + "/";
    }

    internal List<string> Read()
    {
        if (!File.Exists(path) || new FileInfo(path).Length > 32768) return new();
        return File.ReadLines(path).Select(Home).OfType<string>().Distinct().Take(40).ToList();
    }

    internal bool Save(string value)
    {
        var home = Home(value);
        var sites = Read();
        if (home is null || sites.Count >= 40 || sites.Contains(home)) return false;
        sites.Add(home);
        Write(sites);
        return true;
    }

    internal bool Remove(string value)
    {
        var sites = Read();
        if (!sites.Remove(value)) return false;
        Write(sites);
        return true;
    }

    private void Write(List<string> sites)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllLines(temporary, sites); File.Move(temporary, path, overwrite: true); }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
