namespace AdsKill.Windows;

internal sealed class SavedSites(string path)
{
    private const int MaxAddressLength = 2048;
    private const int MaxEntries = 40;
    private const int MaxStoreBytes = MaxEntries * (MaxAddressLength + 2);

    internal static string? Home(string? value)
    {
        if (value is null || value.Length > MaxAddressLength || value.Any(c => char.IsControl(c) || c == '\\')) return null;
        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var u) || u.Scheme != "https"
            || !u.IsDefaultPort || u.UserInfo.Length != 0 || u.Query.Length != 0 || u.Fragment.Length != 0
            || u.HostNameType != UriHostNameType.Dns || !u.IdnHost.Contains('.')) return null;
        var host = u.IdnHost.ToLowerInvariant();
        if (host.EndsWith(".onion", StringComparison.Ordinal) || host.EndsWith(".local", StringComparison.Ordinal)
            || host.EndsWith(".localhost", StringComparison.Ordinal) || host.EndsWith('.')) return null;
        return "https://" + host + "/";
    }

    private static readonly HashSet<string> SensitiveLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        "access", "account", "accounts", "auth", "authenticate", "authentication", "authorize", "callback",
        "cas", "cdn-cgi", "login", "log-in", "logout", "oauth", "oauth2", "oidc", "openid", "openid-connect",
        "passkey", "password", "recover", "reset", "saml", "session", "signin", "sign-in", "signout",
        "sign-out", "sso", "token", "verification", "verify", ".well-known"
    };

    // Preserve legacy stored homes. On a new non-root bookmark, only accept a
    // literal public HTTPS path that does not carry access-related components.
    internal static string? Page(string? value, bool preserveLegacyHome = false)
    {
        var home = Home(value);
        if (home is null) return null;
        var trimmed = value!.Trim();
        const string prefix = "https://";
        if (!trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            || trimmed.Contains('?') || trimmed.Contains('#')) return null;
        int slash = trimmed.IndexOf('/', prefix.Length);
        var authority = trimmed[prefix.Length..(slash < 0 ? trimmed.Length : slash)];
        if (authority.Contains('@') || !Uri.TryCreate(trimmed, UriKind.Absolute, out var u)) return null;
        bool root = slash < 0 || slash == trimmed.Length - 1;
        if (root && preserveLegacyHome) return home;
        var host = u.IdnHost;
        if (new[] { ".test", ".invalid", ".example", ".internal", ".i2p", ".home.arpa" }
            .Any(suffix => host.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            || host.Split('.').Any(IsSensitive)) return null;
        if (root) return home;
        var rawPath = trimmed[slash..];
        if (rawPath != u.AbsolutePath
            || rawPath.Contains("//", StringComparison.Ordinal)
            || rawPath.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '/' or '.' or '-' or '_' or '~'))) return null;
        if (rawPath.Split('/').Any(piece => IsSensitive(piece) || piece.Split('.', '_').Any(IsSensitive))) return null;
        var candidate = home[..^1] + rawPath;
        return candidate.Length <= MaxAddressLength ? candidate : null;
    }

    private static bool IsSensitive(string label) => SensitiveLabels.Contains(label)
        || label.StartsWith("login-", StringComparison.OrdinalIgnoreCase)
        || label.EndsWith("-access", StringComparison.OrdinalIgnoreCase);

    internal List<string> Read()
    {
        if (!File.Exists(path) || new FileInfo(path).Length > MaxStoreBytes) return new();
        return File.ReadLines(path).Select(value => Page(value, preserveLegacyHome: true)).OfType<string>().Distinct().Take(MaxEntries).ToList();
    }

    internal bool Save(string value)
    {
        var page = Page(value);
        var sites = Read();
        if (page is null || sites.Count >= MaxEntries || sites.Contains(page)) return false;
        sites.Add(page);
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
