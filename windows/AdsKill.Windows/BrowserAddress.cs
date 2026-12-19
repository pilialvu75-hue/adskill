using System.Text.RegularExpressions;

namespace AdsKill.Windows;

internal static class BrowserAddress
{
    internal static bool TryAddress(string? text, out Uri? url)
    {
        url = null;
        if (text is null || text.Length > 4096 || text.Any(c => char.IsControl(c) || c == (char)92)
            || !Uri.TryCreate(text.Trim(), UriKind.Absolute, out var u) || u.Fragment.Length != 0
            || u.UserInfo.Length != 0 || !u.IsDefaultPort || u.Scheme != "https"
            || SavedSites.Home(u.GetLeftPart(UriPartial.Authority)) is null) return false;
        url = u;
        return true;
    }

    // Only the explicit address submit action uses this resolver. Renderer events
    // must continue to use TryAddress and the tab's already-approved origin.
    internal static bool TrySubmit(string? input, out Uri? url)
    {
        url = null;
        if (input is null || input.Length > 2048 ||
            input.Any(c => char.IsControl(c) || c == (char)92 ||
                char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format))
            return false;
        var text = input.Trim();
        if (text.Length == 0) return false;
        if (text.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return !text[8..].Split('/', '?', '#')[0].Contains('@') &&
                TryAddress(text, out url);
        var authority = text.Split('/', '?', '#')[0];
        if (!text.Any(char.IsWhiteSpace) &&
            Regex.IsMatch(authority, @"\A[\p{L}\p{N}-]+(?:\.[\p{L}\p{N}-]+)+(?::[0-9]{1,5})?\z"))
            return TryAddress("https://" + text, out url);
        // Never send rejected URLs, credentials, or ambiguous URI syntax to search.
        if (text.Length > 512 || !text.Any(char.IsLetterOrDigit) ||
            !Regex.IsMatch(text, @"\A[\p{L}\p{M}\p{N} '\u2019-]+\z")) return false;
        return TryAddress("https://duckduckgo.com/?q=" + Uri.EscapeDataString(text), out url);
    }

    // Never use renderer IsUserInitiated as proof: scripts may run in a gesture.
    // Called only for a native main-frame link context menu, not navigation events.
    internal static string? CrossSiteLink(string? page, string? frame, bool mainFrame,
        string? link, string? approvedOrigin)
    {
        if (!mainFrame || !string.Equals(page, frame, StringComparison.Ordinal) ||
            !TryAddress(page, out var from) || Origin(from!) != approvedOrigin ||
            SavedSites.Page(from!.GetLeftPart(UriPartial.Path)) is null) return null;
        if (from.Query.Length != 0 &&
            !(from.IdnHost == "duckduckgo.com" && from.AbsolutePath == "/" &&
              from.Query.StartsWith("?q=", StringComparison.Ordinal) &&
              !from.Query.Contains('&') && !from.Query.Contains(';'))) return null;
        var target = SavedSites.Page(link);
        if (!TryAddress(target, out var to) || Origin(to!) == approvedOrigin) return null;
        if (to!.AbsolutePath.Split('/', '.', '_', '-').Any(piece =>
            piece.Equals("redirect", StringComparison.OrdinalIgnoreCase) ||
            piece.Equals("out", StringComparison.OrdinalIgnoreCase) ||
            piece.Equals("go", StringComparison.OrdinalIgnoreCase) ||
            piece.Equals("url", StringComparison.OrdinalIgnoreCase) ||
            piece.Equals("l", StringComparison.OrdinalIgnoreCase) ||
            piece.Equals("r", StringComparison.OrdinalIgnoreCase))) return null;
        return target;
    }

    internal static string Origin(Uri u) => u.GetLeftPart(UriPartial.Authority);
}
