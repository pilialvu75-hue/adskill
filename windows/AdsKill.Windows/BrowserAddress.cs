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
        // A completed DDG web-search page may append exactly ia=web to the
        // canonical resolver URL. Do not accept arbitrary query-bearing sources
        // (which may be authentication/session pages) or alternate search modes.
        if (from.Query.Length != 0 && PublicSearchKey(from.AbsoluteUri) is null) return null;
        var target = ConfirmedDirectPage(candidate);
        if (target is null || !TryAddress(target, out var to) || Origin(to!) == approvedOrigin) return null;
        // A redirect-like URL is an ambiguous destination, even without a query.
        if (IsRedirectLikePath(to!)) return null;
        return target;
    }

    // Only the two exact encodings the native resolver and DDG uses:
    // escaped spaces (%20), or form-encoding spaces (+), optionally followed
    // by precisely ia=web. Re-resolve the decoded ordinary search text.
    internal static string? PublicSearchKey(string? address)
    {
        if (!TryAddress(address, out var page) || page!.AbsoluteUri != address ||
            page.IdnHost != "duckduckgo.com" || page.AbsolutePath != "/" ||
            !page.Query.StartsWith("?q=", StringComparison.Ordinal)) return null;
        const string webMode = "&ia=web";
        bool web = page.Query.EndsWith(webMode, StringComparison.Ordinal);
        string encoded = web ? page.Query[3..^webMode.Length] : page.Query[3..];
        if (!TrySubmit(Uri.UnescapeDataString(encoded.Replace("+", "%20")), out var search)) return null;
        if (search!.IdnHost != "duckduckgo.com" || search.AbsolutePath != "/") return null;
        string canonical=search.AbsoluteUri;
        string expected=canonical+(web?webMode:"");
        string form=canonical.Replace("%20","+")+(web?webMode:"");
        return address==expected||address==form?canonical:null;
    }

    internal static bool EquivalentPublicSearch(string? previous,string? next) =>
        PublicSearchKey(previous) is {} key && key==PublicSearchKey(next);

    // In-memory owner history and ordinary link authority only. Do not
    // relax SavedSites, reopen, pinned audit, authentication or redirect policy.
    internal static string? CommittedPublicHistoryPage(string? address) =>
        PublicSearchKey(address) is not null || IsPublicMozillaLanding(address) ||
            (address is not null && SavedSites.Page(address)==address) ? address :
        ConfirmedDirectPage(address)==address ? address : null;

    // Popup requests never receive a renderer window. Only the exact loaded
    // main frame with a user gesture can offer the existing direct-link UI.
    internal static string? PopupLinkProposal(string? page, string? candidate, string? approvedOrigin,
        bool userInitiated, string? frameSource, uint frameId, uint mainFrameId)
    {
        if (frameId == 0 || frameId != mainFrameId ||
            !string.Equals(frameSource, page, StringComparison.Ordinal)) return null;
        return DirectLinkProposal(page, candidate, approvedOrigin, userInitiated, false, true);
    }

    // This is a one-shot explicit native navigation, not a saved/reopenable
    // locator. Preserve the existing restrictive SavedSites contract. The only
    // query exceptions are the public, fixed-shape YouTube watch identifier
    // and Gemini's public root with a single bounded language parameter.
    internal static string? ConfirmedDirectPage(string? candidate)
    {
        if (candidate is null || candidate.Length > 256) return null;
        if (SavedSites.Page(candidate) is { } publicPage) return publicPage;
        if (!TryAddress(candidate, out var page) || page!.AbsoluteUri != candidate) return null;
        if (Regex.IsMatch(candidate, @"\Ahttps://(?:www\.)?youtube\.com/watch\?v=[A-Za-z0-9_-]{11}\z",
                RegexOptions.CultureInvariant)) return page.AbsoluteUri;
        // Exact public Gemini root, no query forwarding or normalization. The
        // locale is only a two-letter lowercase language or optional uppercase
        // region (e.g. it, en-US). Authentication paths/hosts remain forbidden.
        if (Regex.IsMatch(candidate, @"\Ahttps://gemini\.google\.com/\?hl=[a-z]{2}(?:-[A-Z]{2})?\z",
                RegexOptions.CultureInvariant)) return page.AbsoluteUri;
        return null;
    }

    // Keep the existing guard strict. The distinction is diagnostic only;
    // neither an HTTP redirect nor renderer navigation grants a new origin.
    internal static string? NavigationDenial(string? candidate, string? approvedOrigin, bool redirected)
    {
        if (!TryAddress(candidate, out var uri))
            return redirected
                ? "Reindirizzamento non consentito. Verifica l'indirizzo HTTPS."
                : "Indirizzo bloccato. Per cambiare sito, digita il suo URL HTTPS.";
        // Diagnostic only: Google Authentication is not supported in
        // embedded WebView2 (Microsoft webview2/concepts/browser-features).
        // Never forward the sign-in URI or query, grant an origin, or imply
        // that the system browser session will be available inside ADS Kill.
        if (approvedOrigin == "https://gemini.google.com" &&
            Origin(uri!) == "https://accounts.google.com")
            return "Accedi a Gemini nel browser di sistema (es. Edge): Google non supporta l'accesso in WebView2. La sessione resta separata da ADS Kill.";
        if (Origin(uri!) != approvedOrigin)
            return redirected
                ? "Reindirizzamento esterno bloccato. Apri direttamente l'indirizzo HTTPS finale."
                : "Indirizzo bloccato. Per cambiare sito, digita il suo URL HTTPS.";
        return null;
    }

    // Redirect proposals are a new explicit address choice, not permission
    // to follow the renderer's redirect. Keep both URLs exact and query-free.
    internal static string? PublicRedirectPage(string? candidate) =>
        candidate is { Length: <= 256 } && SavedSites.Page(candidate) == candidate &&
        ConfirmedDirectPage(candidate) == candidate ? candidate : null;

    // Verified Mozilla migration: the official /<locale>/firefox/new/ page
    // currently sends a fixed, public source marker to firefox.com. Keep it
    // exact and paired to the same locale; never accept arbitrary queries.
    private static bool IsPublicMozillaLanding(string? candidate) =>
        candidate is not null && Regex.IsMatch(candidate,
            @"\Ahttps://www\.firefox\.com/[a-z]{2}(?:-[A-Z]{2})?/\?redirect_source=mozilla-org\z",
            RegexOptions.CultureInvariant);

    private static string? MozillaMigrationTarget(string? source,string? candidate)
    {
        if(source is null||!IsPublicMozillaLanding(candidate))return null;
        var match=Regex.Match(source,
            @"\Ahttps://www\.mozilla\.org/(?<locale>[a-z]{2}(?:-[A-Z]{2})?)/firefox/new/\z",
            RegexOptions.CultureInvariant);
        if(!match.Success)return null;
        return candidate=="https://www.firefox.com/"+match.Groups["locale"].Value+
            "/?redirect_source=mozilla-org"?candidate:null;
    }

    internal static string? RedirectProposal(string? source, string? candidate, string? approvedOrigin)
    {
        if (PublicRedirectPage(source) is null ||
            (PublicRedirectPage(candidate) ?? MozillaMigrationTarget(source,candidate)) is not { } target ||
            !TryAddress(source, out var from) || Origin(from!) != approvedOrigin ||
            !TryAddress(target, out var to) || Origin(to!) == approvedOrigin) return null;
        // Ambiguous redirect-like target paths are not final destinations.
        if (IsRedirectLikePath(to!)) return null;
        return target;
    }

    private static bool IsRedirectLikePath(Uri uri) => uri.AbsolutePath.Split('/', '.', '_', '-').Any(piece =>
        piece.Equals("redirect", StringComparison.OrdinalIgnoreCase) ||
        piece.Equals("out", StringComparison.OrdinalIgnoreCase) ||
        piece.Equals("go", StringComparison.OrdinalIgnoreCase) ||
        piece.Equals("url", StringComparison.OrdinalIgnoreCase) ||
        piece.Equals("l", StringComparison.OrdinalIgnoreCase) ||
        piece.Equals("r", StringComparison.OrdinalIgnoreCase));

    internal static string Origin(Uri u) => u.GetLeftPart(UriPartial.Authority);
}

// Explicit compatibility lane: URI safety only, not origin permission.
// This is syntactic public-host validation, not a DNS/IP rebinding defense;
// the WebView continues to enforce standard TLS and network security.
internal static class OrdinaryBrowserAddress
{
    internal static bool TryAddress(string? text,out Uri? address) {
        address=null;
        if(text is null||text.Length>4096||text.Any(c=>char.IsControl(c)||c=='\\'||
            char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format)||
            !Uri.TryCreate(text.Trim(),UriKind.Absolute,out var uri)||uri.Scheme!="https"||
            uri.UserInfo.Length!=0||!uri.IsDefaultPort||uri.HostNameType!=UriHostNameType.Dns)return false;
        string host=uri.IdnHost.ToLowerInvariant();
        if(!host.Contains('.')||host.EndsWith('.')||System.Net.IPAddress.TryParse(host,out _)||
            host.Split('.').Any(label=>label.Length==0||label=="localhost"||
                label.Any(c=>!(char.IsAsciiLetterOrDigit(c)||c=='-'))||label[0]=='-'||label[^1]=='-')||
            new[]{".onion",".local",".localhost",".internal",".intranet",".test",".invalid",".example",".i2p",".home.arpa"}
                .Any(suffix=>host.EndsWith(suffix,StringComparison.Ordinal)))return false;
        address=uri;return true;
    }
    internal static string? Denial(string? text) {
        if(!TryAddress(text,out var uri))return "Indirizzo non consentito: usa un sito HTTPS pubblico.";
        if(uri!.IdnHost=="accounts.google.com"||uri.IdnHost.EndsWith(".accounts.google.com",StringComparison.Ordinal))
            return "Accedi a Google nel browser di sistema: l’accesso OAuth non è supportato in WebView2.";
        return null;
    }
    internal static bool TrySubmit(string? input,out Uri? uri) {
        uri=null;
        if(input is null||input.Length>2048||input.Any(c=>char.IsControl(c)||c=='\\'||
            char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format))return false;
        var text=input.Trim();
        if(text.StartsWith("https://",StringComparison.OrdinalIgnoreCase))return TryAddress(text,out uri);
        var authority=text.Split('/','?','#')[0];
        if(!text.Any(char.IsWhiteSpace)&&Regex.IsMatch(authority,@"\A[\p{L}\p{N}-]+(?:\.[\p{L}\p{N}-]+)+(?::[0-9]{1,5})?\z"))
            return TryAddress("https://"+text,out uri);
        return BrowserAddress.TrySubmit(text,out var ordinary)&&TryAddress(ordinary!.AbsoluteUri,out uri);
    }
    internal static bool FrameAllowed(string? text)=>text=="about:blank"||Denial(text) is null;
}

// Native address text is only presentation. Keep a submitted address or
// genuinely completed document as the baseline for unsent user drafts.
// A same-document change can update that baseline but never authorize a page.
internal sealed class BrowserAddressDisplay
{
    private string _lastNavigatedAddress = "";
    private bool _completedDocument;
    private bool _hasDraft;

    internal void BeginDocument() => _completedDocument = false;
    internal void MarkCompleted() => _completedDocument = true;

    // Only a native edit may relinquish a draft by deliberately returning
    // to the current address. A renderer route with coincidentally identical
    // text must not erase the user's ownership of an unsent draft.
    internal void AddressEdited(string displayed) =>
        _hasDraft = !string.Equals(displayed, _lastNavigatedAddress, StringComparison.Ordinal);

    internal string SetNavigatedAddress(string displayed, string address, bool preserveDraft = false)
    {
        _lastNavigatedAddress = address;
        if (!preserveDraft) _hasDraft = false;
        return _hasDraft ? displayed : address;
    }

    internal string SourceChanged(string displayed, string? source, string? approvedOrigin,
        bool isNewDocument, bool isBlank, bool compatibility=false)
    {
        // New-document addresses are still adopted only by the existing
        // latest successful NavigationCompleted path, not this event.
        if (isNewDocument) {
            BeginDocument();
            return displayed;
        }
        if (!_completedDocument || isBlank ||
            (compatibility? OrdinaryBrowserAddress.Denial(source) is not null ||
                !OrdinaryBrowserAddress.TryAddress(source,out var uri) || BrowserAddress.Origin(uri!)!=approvedOrigin:
                BrowserAddress.NavigationDenial(source, approvedOrigin, false) is not null))
            return displayed;
        return SetNavigatedAddress(displayed, source!, preserveDraft: true);
    }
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

// Ordinary native chrome only. The audit/Nexus completed-document receipt
// still requires its original exact successful HTTP gate. Never infer that
// a renderer route, error page, frame response, or failed transport loaded.
internal sealed class BrowserNormalDocument
{
    internal enum Evidence { None, FullHttp, KnownHistory, PartialHttp }
    private const int MaxKnownPages = 48;
    private readonly HashSet<string> _known = new(StringComparer.Ordinal);
    private readonly Queue<string> _order = new();
    private ulong? _navigationId;
    private string? _candidate;
    private bool _historyOrReload, _content, _dom, _exactOwnerHistory;

    internal void Reset(bool forgetKnown = false)
    {
        _navigationId = null; _candidate = null; _historyOrReload = _content = _dom = _exactOwnerHistory = false;
        if (forgetKnown) { _known.Clear(); _order.Clear(); }
    }

    private static bool ExactApproved(string? source, string? approvedOrigin) =>
        approvedOrigin is not null && BrowserAddress.TryAddress(source, out var u) &&
        u!.AbsoluteUri == source && BrowserAddress.Origin(u) == approvedOrigin;

    internal void Begin(ulong id, string? candidate, string? approvedOrigin, bool historyOrReload, bool exactOwnerHistory=false)
    {
        Reset();
        if (!ExactApproved(candidate, approvedOrigin)) return;
        _navigationId = id; _candidate = candidate; _historyOrReload = historyOrReload;
        _exactOwnerHistory=historyOrReload&&exactOwnerHistory&&BrowserAddress.CommittedPublicHistoryPage(candidate)==candidate;
    }

    private bool Current(ulong id, string? actual, string? approvedOrigin) =>
        _navigationId == id && string.Equals(actual, _candidate, StringComparison.Ordinal) &&
        ExactApproved(actual, approvedOrigin);

    internal void ContentLoading(ulong id, string? actual, string? approvedOrigin, bool errorPage)
    {
        if (!Current(id, actual, approvedOrigin)) return;
        _content = !errorPage; _dom = false;
    }

    internal void DomLoaded(ulong id, string? actual, string? approvedOrigin)
    {
        if (Current(id, actual, approvedOrigin) && _content) _dom = true;
    }

    internal Evidence Complete(ulong id, string? actual, string? approvedOrigin,
        bool succeeded, int httpStatus, bool connectionAborted)
    {
        if (_navigationId != id) return Evidence.None;
        var evidence = Evidence.None;
        if (Current(id, actual, approvedOrigin)) {
            if (succeeded && httpStatus is >= 200 and < 300) {
                evidence = Evidence.FullHttp;
                // Only known successful *bookmark-safe* exact public URLs
                // can restore local chrome on a no-response history/reload.
                if (SavedSites.Page(actual) is not null && _known.Add(actual!)) {
                    _order.Enqueue(actual!);
                    if (_order.Count > MaxKnownPages) _known.Remove(_order.Dequeue());
                }
            } else if (succeeded && _historyOrReload && httpStatus is 0 or 304 &&
                (_known.Contains(actual!) || _exactOwnerHistory)) {
                evidence = Evidence.KnownHistory;
            } else if (!succeeded && connectionAborted && httpStatus is >= 200 and < 300 &&
                _content && _dom) {
                // A page may stop further image/script loads after its main
                // DOM loaded. This is explicitly partial, not audit success.
                evidence = Evidence.PartialHttp;
            }
        }
        Reset();
        return evidence;
    }
}

// Ordinary tab session memory, never persisted. A native Back/Forward click
// creates a short, single-use lease. Only the exact WebView BackOrForward
// event for a previously committed eligible address can switch origin.
// An arbitrary renderer history call, redirect, first-seen route or stale
// lease remains subject to the existing origin guard.
internal sealed class BrowserOwnerHistory
{
    private const int MaxKnown=48;
    private const long LeaseMs=2000;
    private readonly HashSet<string> _known=new(StringComparer.Ordinal);
    private readonly Queue<string> _order=new();
    private sealed record Lease(string Source,string Origin,long Deadline);
    private Lease? _pending;

    internal void Remember(string? address)
    {
        if (BrowserAddress.CommittedPublicHistoryPage(address)!=address || address is null || !_known.Add(address)) return;
        _order.Enqueue(address);
        if (_order.Count>MaxKnown) _known.Remove(_order.Dequeue());
    }

    internal void RememberEquivalentSearch(string? previous,string? next)
    {
        if(previous is not null&&_known.Contains(previous)&&BrowserAddress.EquivalentPublicSearch(previous,next))
            Remember(next);
    }

    internal void Arm(string? current,string? approvedOrigin,long now)
    {
        Cancel();
        if(current is null||approvedOrigin is null||!_known.Contains(current)||
           !BrowserAddress.TryAddress(current,out var source)||BrowserAddress.Origin(source!)!=approvedOrigin)return;
        _pending=new(current,approvedOrigin,now+LeaseMs);
    }

    internal bool Consume(string? current,string? target,string? approvedOrigin,bool backOrForward,
        bool redirected,bool visible,long now)
    {
        var lease=_pending;Cancel();
        return lease is not null && visible && backOrForward && !redirected && now<=lease.Deadline &&
            current==lease.Source && approvedOrigin==lease.Origin && target is not null &&
            target!=lease.Source && _known.Contains(target) && BrowserAddress.CommittedPublicHistoryPage(target)==target;
    }

    internal void Cancel()=>_pending=null;
}

// One offer per explicitly submitted top-level navigation. This tracker has
// no transport access; a blocked redirect remains canceled until the owner
// chooses a separate address action. No offer is made after that fresh hop.
internal sealed class ExplicitRedirectNavigation
{
    internal sealed record Offer(string Source, string Destination, ulong NavigationId);

    private string? _source;
    private ulong? _navigationId;
    private Offer? _pending;
    private bool _canceled;

    internal void BeginExplicit(string? address)
    {
        Reset();
        _source = BrowserAddress.PublicRedirectPage(address);
    }

    internal void Observe(ulong id, string? candidate, string? approvedOrigin,
        bool redirected, bool newDocument, bool denied, bool active)
    {
        if (_source is null) return;
        if (!active || _pending is not null) { Reset(); return; }
        if (_navigationId is null) {
            // Bind the first permitted, initial navigation event to the exact
            // address submitted from native chrome, never to renderer input.
            if (!denied && !redirected && newDocument &&
                string.Equals(_source, candidate, StringComparison.Ordinal))
                _navigationId = id;
            else Reset();
            return;
        }
        if (_navigationId != id) { Reset(); return; }
        if (!denied) return;
        if (!redirected || !newDocument ||
            BrowserAddress.RedirectProposal(_source, candidate, approvedOrigin) is not { } target) {
            Reset();
            return;
        }
        _pending = new(_source, target, id);
    }

    internal Offer? Complete(ulong id, bool succeeded, bool operationCanceled)
    {
        if (_navigationId != id) return null;
        if (_pending is not null && !succeeded && operationCanceled && !_canceled) {
            _canceled = true;
            return _pending;
        }
        Reset();
        return null;
    }

    internal bool IsCurrent(Offer offer, string address, string? approvedOrigin) =>
        _canceled && ReferenceEquals(_pending, offer) &&
        string.Equals(address, offer.Source, StringComparison.Ordinal) &&
        BrowserAddress.RedirectProposal(offer.Source, offer.Destination, approvedOrigin) == offer.Destination;

    internal void InvalidateAddress(string address)
    {
        if (_source is not null && !string.Equals(address, _source, StringComparison.Ordinal)) Reset();
    }

    internal void Discard(Offer offer)
    {
        if (ReferenceEquals(_pending, offer)) Reset();
    }

    internal void Reset()
    {
        _source = null;
        _navigationId = null;
        _pending = null;
        _canceled = false;
    }
}
