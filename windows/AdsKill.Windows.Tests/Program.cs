using AdsKill.Windows;
using System.Text;

static void Verify(bool ok, string reason)
{
    if (!ok) throw new Exception("FAILED: " + reason);
    Console.WriteLine("PASS: " + reason);
}

string original = "# original entry\r\n127.0.0.1 localhost\r\n";
string protectedHosts = HostsSections.Enable(original);
Verify(HostsSections.IsEnabled(protectedHosts), "enable protection");
Verify(protectedHosts.Contains("0.0.0.0 ad.doubleclick.net"), "IPv4 mapping");
Verify(protectedHosts.Contains(":: ad.doubleclick.net"), "IPv6 mapping");
Verify(HostsSections.Enable(protectedHosts) == protectedHosts, "idempotent enable");
Verify(HostsSections.Disable(protectedHosts) == original, "preserve original and disable");
Verify(HostsSections.Disable(original) == original, "idempotent disable");
Verify(HostsDiagnostics.HasBlockRows(protectedHosts, "ad.doubleclick.net"),
    "diagnostic recognizes complete ad domain mappings");
Verify(!HostsDiagnostics.HasBlockRows(original, "ad.doubleclick.net"),
    "diagnostic does not claim blocking without HOSTS entries");
Verify(!HostsDiagnostics.HasBlockRows(
    protectedHosts.Replace(":: ad.doubleclick.net", ":: ad.example.invalid"), "ad.doubleclick.net"),
    "diagnostic rejects missing IPv6 mapping");
Verify(!HostsDiagnostics.HasBlockRows(protectedHosts, "www.wewardapp.com"),
    "diagnostic does not invent a WeWard-specific blocking rule");


string userChange = protectedHosts.Replace(
    "# original entry", "# modified by another app");
Verify(HostsSections.Disable(userChange).StartsWith("# modified by another app"),
    "preserve external changes");

bool malformedRejected = false;
try { HostsSections.Disable(original + HostsSections.StartMarker + "\n"); }
catch (InvalidOperationException) { malformedRejected = true; }
Verify(malformedRejected, "reject corrupt marker section");

bool duplicateRejected = false;
try { HostsSections.Enable(protectedHosts + HostsSections.StartMarker + "\n" + HostsSections.EndMarker + "\n"); }
catch (InvalidOperationException) { duplicateRejected = true; }
Verify(duplicateRejected, "reject duplicate marker sections");

byte[] utf8 = Encoding.UTF8.GetBytes("# Café by another app\r\n");
Verify(HostsSections.Encode(HostsSections.Disable(HostsSections.Enable(
    HostsSections.Decode(utf8)))).SequenceEqual(utf8), "round-trip original UTF-8 bytes");

bool utf16Rejected = false;
try { HostsSections.Decode(new byte[] { 0xff, 0xfe, 0x41, 0x00 }); }
catch (InvalidOperationException) { utf16Rejected = true; }
Verify(utf16Rejected, "reject UTF-16 to prevent corruption");

Console.WriteLine("Ads Kill Windows HOSTS section tests OK.");

Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.1-beta2", "adskill-windows-v0.2.1-beta1"), "detect next beta");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.1", "adskill-windows-v0.2.1-beta1"), "detect stable");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.2-beta1", "adskill-windows-v0.2.1-beta1"), "legacy accepts new build");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta4"), "ignore current beta4");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta3"), "never downgrade to beta3");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta4", "adskill-windows-v0.2.3-beta3"), "installed beta3 discovers candidate beta4");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta2"), "never downgrade to beta2");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta3", "adskill-windows-v0.2.3-beta2"), "installed beta2 discovers candidate beta3");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta2", "adskill-windows-v0.2.3-beta1"), "installed beta1 discovers candidate beta2");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.1.0"), "ignore obsolete");
Verify(!GithubReleaseUpdater.IsNewer("invalid-v99.0.0"), "reject alien tag");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.0-beta0"), "reject invalid beta");

var testPath = Path.Combine(Path.GetTempPath(), "adskill-" + Guid.NewGuid(), "sites.txt");
try {
    var sites = new SavedSites(testPath);
    Verify(sites.Read().Count == 0, "missing favorites is empty");
    Directory.CreateDirectory(Path.GetDirectoryName(testPath)!);
    File.WriteAllText(testPath, "https://example.com/\n");
    Verify(sites.Save("https://EXAMPLE.COM:443/news/Read-1"), "save exact HTTPS page");
    Verify(!sites.Save("https://example.com/news/Read-1"), "deduplicate exact canonical address");
    Verify(sites.Save("https://example.com/other"), "keep distinct pages on the same host");
    Verify(!sites.Save("https://example.com/share?token=sample"), "reject sensitive query");
    Verify(!sites.Save("https://example.com/share?"), "reject empty query marker");
    Verify(!sites.Save("https://name:secret@example.com/"), "reject credentials");
    Verify(!sites.Save("https://@example.com/"), "reject empty user-info syntax");
    Verify(!sites.Save("http://example.com/"), "reject HTTP");
    Verify(!sites.Save("https://example.com:444/"), "reject nonstandard port");
    Verify(!sites.Save("https://example.com/#fragment"), "reject fragment");
    Verify(!sites.Save("https://127.0.0.1/"), "reject literal address");
    Verify(!sites.Save("https://sample.onion/"), "reject onion");
    Verify(!sites.Save("https://sample.internal/read/1"), "reject internal subpage");
    Verify(!sites.Save("https://auth.example.com/read/1") && !sites.Save("https://auth.example.com/"),
        "reject an auth subdomain for new bookmarks");
    Verify(!sites.Save("https://example.com/account/overview"), "reject account path");
    Verify(!sites.Save("https://example.com/public/%61uth"), "reject encoded path");
    Verify(!sites.Save("https://example.com/public/../other"), "reject rewritten path");
    Verify(new SavedSites(testPath).Read().SequenceEqual(new [] {
        "https://example.com/", "https://example.com/news/Read-1", "https://example.com/other"
    }), "round trip exact paths and legacy home");
    Verify(sites.Remove("https://example.com/news/Read-1") && sites.Read().Count == 2, "remove exact saved page");
    File.Delete(testPath);
    var longPagePrefix = "https://example.com/" + new string('a', 2000) + "/";
    for (int i = 0; i < 40; ++i)
        if (!sites.Save(longPagePrefix + i)) throw new Exception("long address fixture rejected");
    Verify(sites.Read().Count == 40
        && !sites.Save(longPagePrefix + "extra"), "full long-entry list round trips within its size cap");
}
finally { if (Directory.Exists(Path.GetDirectoryName(testPath))) Directory.Delete(Path.GetDirectoryName(testPath)!, true); }

Verify(HostsElevation.Parse(new[] { "--hosts-enable" }) == HostsCommand.Enable, "exact allowlisted enable");
Verify(HostsElevation.Parse(new[] { "--hosts-disable" }) == HostsCommand.Disable, "exact allowlisted disable");
Verify(HostsElevation.Parse(new[] { "--hosts-reward-60" }) == HostsCommand.Reward, "fixed reward timer");
Verify(HostsElevation.Parse(new[] { "--hosts-enable", "C:/fake/hosts" }) is null, "reject extra path");
Verify(HostsElevation.Parse(new[] { "https://example.com/" }) is null, "reject URL as command");
Verify(HostsElevation.ExecuteChild(new[] { "--HOSTS-enable" }) == 2, "reject unknown option before elevation");

var rollback = Path.Combine(Path.GetTempPath(), "adskill-hosts-" + Guid.NewGuid());
Directory.CreateDirectory(rollback);
string testHosts = Path.Combine(rollback, "hosts");
string testBackups = Path.Combine(rollback, "backups");
File.WriteAllBytes(testHosts, utf8);
try {
    bool failed = false;
    try {
        HostsStore.SetProtectedCore(testHosts, testBackups, true,
            (_, _, _, _) => throw new IOException("fixture replacement rejected"),
            () => throw new InvalidOperationException("do not flush DNS after failure"));
    } catch (IOException) { failed = true; }
    Verify(failed && File.ReadAllBytes(testHosts).SequenceEqual(utf8), "failed atomic replacement preserves original HOSTS");
    Verify(Directory.GetFiles(testBackups).Length == 1
        && File.ReadAllBytes(Directory.GetFiles(testBackups)[0]).SequenceEqual(utf8), "exact backup survives failure");
    Verify(!Directory.EnumerateFiles(rollback, "hosts.adskill-*").Any(), "clean temporary file on failure");
    Verify(HostsStore.SetProtectedCore(testHosts, testBackups, true, File.Replace, () => null).Changed, "enable fixture");
    Verify(HostsStore.SetProtectedCore(testHosts, testBackups, false, File.Replace, () => null).Changed, "remove fixture rules");
    Verify(File.ReadAllBytes(testHosts).SequenceEqual(utf8), "fixture hosts round trip");
}
finally { Directory.Delete(rollback, true); }

Verify(BrowserAddress.TryAddress("https://example.com/watch?v=fixture", out var video)
    && BrowserAddress.Origin(video!) == "https://example.com", "HTTPS video address and exact origin");
Verify(!BrowserAddress.TryAddress("HTTP://example.com/", out _), "deny non-TLS");
Verify(!BrowserAddress.TryAddress("https://user@example.com/", out _), "deny user-info");
Verify(!BrowserAddress.TryAddress("https://example.com:444/", out _), "deny nonstandard port");
Verify(!BrowserAddress.TryAddress("file:///C:/Windows/", out _), "deny local files");
Verify(!BrowserAddress.TryAddress("https://example.onion/", out _), "deny Tor addresses in WebView2");
Verify(BrowserAddress.TryAddress("https://access.example.org/login", out var access)
    && BrowserAddress.Origin(access!) != BrowserAddress.Origin(video!), "different auth origin is not approved by current page");


Verify(BrowserAddress.TrySubmit("parole sintetiche", out var search)
    && search!.AbsoluteUri == "https://duckduckgo.com/?q=parole%20sintetiche", "explicit text search");
Verify(BrowserAddress.TrySubmit("météo paris", out var unicodeSearch)
    && unicodeSearch!.AbsoluteUri == "https://duckduckgo.com/?q=m%C3%A9t%C3%A9o%20paris", "search encoding");
Verify(BrowserAddress.TrySubmit("example.com/lettura", out var host)
    && host!.AbsoluteUri == "https://example.com/lettura", "schemeless public HTTPS host");
Verify(BrowserAddress.TrySubmit("example.com:443", out var portHost)
    && portHost!.AbsoluteUri == "https://example.com/", "schemeless default TLS port");
foreach (var entry in new[] { "https://", "http://example.com", "//example.com", "example.com:444",
    "file:///C:/Windows/", "utente:segreto@example.com", "https://@example.com",
    "name@example.com", "example.com/?token=sample#", "https://esempio .com", "127.0.0.1",
    "http: sito", "query /path", "   " })
    Verify(!BrowserAddress.TrySubmit(entry, out _), "deny URL-like input without search fallback");
Verify(!BrowserAddress.TryAddress("parole sintetiche", out _), "renderer guard never searches on navigation");


const string searchOrigin = "https://duckduckgo.com";
const string searchPage = "https://duckduckgo.com/?q=fixture%20navigation";
const string targetLink = "https://example.net/read/1";
Verify(BrowserAddress.CrossSiteLink(searchPage, searchPage, true, targetLink, searchOrigin) == targetLink,
    "direct cross-origin link can be offered from a native main-frame search result");
Verify(BrowserAddress.CrossSiteLink(searchPage, searchPage, false, targetLink, searchOrigin) is null
    && BrowserAddress.CrossSiteLink(searchPage, "https://duckduckgo.com/frame", true, targetLink, searchOrigin) is null
    && BrowserAddress.CrossSiteLink(searchPage, searchPage, true, targetLink, "https://example.org") is null,
    "a child frame or unapproved document cannot offer a cross-origin link");
foreach (var blocked in new[] {
    "https://example.net/out", "https://example.net/redirect/path", "https://example.net/%72edirect",
    "https://example.net/read?token=sample", "https://example.net/read#part", "https://example.net/account/read",
    "https://name:password@example.net/", "https://@example.net", "https://auth.example.net/",
    "https://example.net:81/", "https://127.0.0.1/", "https://example.test/", "http://example.net/",
    "https://duckduckgo.com/read" })
    Verify(BrowserAddress.CrossSiteLink(searchPage, searchPage, true, blocked, searchOrigin) is null,
        "do not offer an unsafe, ambiguous, or same-origin URL");
foreach (var unavailable in new[] { "https://duckduckgo.com/login", "https://access.example.org/",
    "https://example.org/read?token=sample", "https://duckduckgo.com/?q=test&token=sample" })
    Verify(BrowserAddress.CrossSiteLink(unavailable, unavailable, true, targetLink,
        new Uri(unavailable).GetLeftPart(UriPartial.Authority)) is null,
        "do not offer a link from an authentication-like or ambiguous document");
