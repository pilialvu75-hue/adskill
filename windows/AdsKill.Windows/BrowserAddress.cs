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

    // The WebView gesture flag is only a UI hint; it never grants an origin.
    // A native default-No confirmation must approve the exact proposed destination.
    internal static string? DirectLinkProposal(string? page, string? candidate, string? approvedOrigin,
        bool userInitiated, bool redirected, bool newDocument)
    {
        if (!userInitiated || redirected || !newDocument || approvedOrigin is null ||
            !TryAddress(page, out var from) || Origin(from!) != approvedOrigin ||
            SavedSites.Page(from!.GetLeftPart(UriPartial.Path)) is null) return null;
        // The resolver emits precisely this search URL. Do not accept arbitrary
        // query-bearing sources (which may be authentication/session pages).
        if (from.Query.Length != 0 &&
            !(from.IdnHost == "duckduckgo.com" && from.AbsolutePath == "/" &&
              from.Query.StartsWith("?q=", StringComparison.Ordinal) &&
              TrySubmit(Uri.UnescapeDataString(from.Query[3..]), out var search) &&
              search!.AbsoluteUri == from.AbsoluteUri)) return null;
        var target = ConfirmedDirectPage(candidate);
        if (target is null || !TryAddress(target, out var to) || Origin(to!) == approvedOrigin) return null;
        // A redirect-like URL is an ambiguous destination, even without a query.
        if (to!.AbsolutePath.Split('/', '.', '_', '-').Any(piece =>
            piece.Equals("redirect", StringComparison.OrdinalIgnoreCase) ||
            piece.Equals("out", StringComparison.OrdinalIgnoreCase) ||
            piece.Equals("go", StringComparison.OrdinalIgnoreCase) ||
            piece.Equals("url", StringComparison.OrdinalIgnoreCase) ||
            piece.Equals("l", StringComparison.OrdinalIgnoreCase) ||
            piece.Equals("r", StringComparison.OrdinalIgnoreCase))) return null;
        return target;
    }

    // This is a one-shot explicit native navigation, not a saved/reopenable
    // locator. Preserve the existing restrictive SavedSites contract. The only
    // query exception is the public, fixed-shape YouTube watch identifier.
    internal static string? ConfirmedDirectPage(string? candidate)
    {
        if (candidate is null || candidate.Length > 256) return null;
        if (SavedSites.Page(candidate) is { } publicPage) return publicPage;
        if (!TryAddress(candidate, out var video) ||
            !Regex.IsMatch(candidate, @"\Ahttps://(?:www\.)?youtube\.com/watch\?v=[A-Za-z0-9_-]{11}\z",
                RegexOptions.CultureInvariant) ||
            video!.AbsoluteUri != candidate) return null;
        return video!.AbsoluteUri;
    }

    // Keep the existing guard strict. The distinction is diagnostic only;
    // neither an HTTP redirect nor renderer navigation grants a new origin.
    internal static string? NavigationDenial(string? candidate, string? approvedOrigin, bool redirected)
    {
        if (!TryAddress(candidate, out var uri))
            return redirected
                ? "Reindirizzamento non consentito. Verifica l'indirizzo HTTPS."
                : "Indirizzo bloccato. Per cambiare sito, digita il suo URL HTTPS.";
        if (Origin(uri!) != approvedOrigin)
            return redirected
                ? "Reindirizzamento esterno bloccato. Apri direttamente l'indirizzo HTTPS finale."
                : "Indirizzo bloccato. Per cambiare sito, digita il suo URL HTTPS.";
        return null;
    }

    internal static string Origin(Uri u) => u.GetLeftPart(UriPartial.Authority);
}

// A top-level policy cancellation completes asynchronously. Keep its reason
// for that navigation only, rather than replacing it with a generic failure
// or applying an older completion to a newer address.
internal sealed class BrowserNavigationStatus
{
    private ulong? _navigationId;
    private string? _denial;

    internal void Begin(ulong navigationId, string? denial)
    {
        _navigationId = navigationId;
        _denial = denial;
    }

    internal void Reset()
    {
        _navigationId = null;
        _denial = null;
    }

    internal string? Complete(ulong navigationId, bool succeeded, string webErrorStatus)
    {
        if (_navigationId != navigationId) return null;
        var message = _denial ?? (succeeded ? "Pagina HTTPS" :
            $"Navigazione non completata ({webErrorStatus}). Riprova l'indirizzo HTTPS.");
        Reset();
        return message;
    }
}
