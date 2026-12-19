namespace AdsKill.Windows;

// Browser event adapter must bind this instance to one dedicated WebView2 and
// suppress persistence/export for its entire lifetime, including after return.
internal sealed class AivexusAccessPolicy
{
    private const string Front = "aivexus.pages.dev";
    private const string Identity = "aivexus-pages.cloudflareaccess.com";
    private enum Stage { AwaitFront, FrontChain, AwaitIdentityCommit, Identity, IdentityChain, AwaitReturnCommit, Done, Failed }
    private readonly string expectedReturn;
    private Stage stage;
    private ulong chain;
    private int hops;

    private AivexusAccessPolicy(string url) => expectedReturn = url;

    internal static AivexusAccessPolicy? Create(string requested)
    {
        if (!Parse(requested, out var target) || target.Host != Front
            || target.Query.Length != 0 || target.Fragment.Length != 0) return null;
        return new(target.AbsoluteUri);
    }

    internal bool AdmitTopLevel(string source, ulong id, bool redirected, bool userGesture)
    {
        if (!Parse(source, out var target) || target.Fragment.Length != 0) return false;
        bool exactReturn = target.AbsoluteUri.Equals(expectedReturn, StringComparison.Ordinal);
        string rawPath = source.Split('?', 2)[0];
        bool access = AccessEndpoint(target) && rawPath == target.GetLeftPart(UriPartial.Path);
        switch (stage)
        {
            case Stage.AwaitFront when !redirected && userGesture && exactReturn:
                chain = id; stage = Stage.FrontChain; return true;
            case Stage.FrontChain when redirected && chain == id && access:
                stage = Stage.AwaitIdentityCommit; return true;
            case Stage.AwaitIdentityCommit when redirected && chain == id && access && hops < 4:
                hops++; return true;
            case Stage.Identity when !redirected && userGesture && id != chain && access:
                chain = id; hops = 0; stage = Stage.IdentityChain; return true;
            case Stage.IdentityChain when redirected && chain == id && exactReturn:
                stage = Stage.AwaitReturnCommit; return true;
            case Stage.IdentityChain when redirected && chain == id && access && hops < 4:
                hops++; return true;
            default:
                return false;
        }
    }

    // Use top-level NavigationCompleted and CoreWebView2.Source. No query retained.
    internal void OnTopLevelComplete(ulong id, bool success, string currentSource)
    {
        if (id != chain) return;
        if (!success || !Parse(currentSource, out var target) || target.Fragment.Length != 0)
        {
            stage = Stage.Failed; return;
        }
        stage = stage switch
        {
            Stage.AwaitIdentityCommit when AccessEndpoint(target) => Stage.Identity,
            Stage.IdentityChain when AccessEndpoint(target) => Stage.Identity,
            Stage.FrontChain or Stage.AwaitReturnCommit when target.AbsoluteUri == expectedReturn => Stage.Done,
            _ => Stage.Failed
        };
    }

    private static bool AccessEndpoint(Uri uri) =>
        uri.Host == Identity && uri.AbsolutePath.StartsWith("/cdn-cgi/access/", StringComparison.Ordinal)
        && !uri.AbsolutePath.Contains("..", StringComparison.Ordinal)
        && !uri.AbsolutePath.Contains("//", StringComparison.Ordinal)
        && uri.AbsolutePath.All(c => char.IsAsciiLetterOrDigit(c) || c is '/' or '-' or '_' or '.');

    private static bool Parse(string source, out Uri target)
    {
        target = null!;
        if (string.IsNullOrEmpty(source) || source.Length > 8192
            || !source.StartsWith("https://", StringComparison.Ordinal)
            || source.Any(c => c <= 32 || c >= 127 || c == '\\')
            || source.Contains('#') || !Uri.TryCreate(source, UriKind.Absolute, out var parsed)
            || parsed.Scheme != Uri.UriSchemeHttps || !parsed.IsDefaultPort || parsed.UserInfo.Length != 0)
            return false;
        target = parsed;
        return true;
    }
}
