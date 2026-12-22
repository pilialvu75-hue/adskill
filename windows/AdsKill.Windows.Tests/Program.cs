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
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta6"), "ignore current beta6");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta6", "adskill-windows-v0.2.3-beta5"), "installed beta5 discovers candidate beta6");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta4"), "never downgrade to beta4");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta5", "adskill-windows-v0.2.3-beta4"), "installed beta4 discovers candidate beta5");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta3"), "never downgrade to beta3");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta4", "adskill-windows-v0.2.3-beta3"), "installed beta3 discovers candidate beta4");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta2"), "never downgrade to beta2");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta3", "adskill-windows-v0.2.3-beta2"), "installed beta2 discovers candidate beta3");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta2", "adskill-windows-v0.2.3-beta1"), "installed beta1 discovers candidate beta2");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.1.0"), "ignore obsolete");
Verify(!GithubReleaseUpdater.IsNewer("invalid-v99.0.0"), "reject alien tag");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.0-beta0"), "reject invalid beta");
Verify(GithubReleaseUpdater.GetSetupReleasePage()?.AbsoluteUri ==
    "https://github.com/pilialvu75-hue/adskill/releases/tag/adskill-windows-v0.2.3-beta6",
    "Setup opens the official release for the installed version even without an update");
Verify(GithubReleaseUpdater.GetSetupReleasePage("adskill-windows-v0.2.3-beta7")?.AbsoluteUri ==
    "https://github.com/pilialvu75-hue/adskill/releases/tag/adskill-windows-v0.2.3-beta7",
    "Setup uses the official release page for a detected update");
foreach (var invalidSetupTag in new[] { "https://example.net", "adskill-windows-v0.2.3-beta6/../x",
    "adskill-windows-v0.2.3-beta4\n", "adskill-windows-v0.2.3-beta6?x=y", "adskill-windows-v0.2.3-beta0" })
    Verify(GithubReleaseUpdater.GetSetupReleasePage(invalidSetupTag) is null, "reject malformed Setup tag");

const string setupTag = "adskill-windows-v0.2.3-beta7";
const string setupFilename = "AdsKill-Windows-v0.2.3-beta7-win-x64-Setup.exe";
const string setupUrl = "https://github.com/pilialvu75-hue/adskill/releases/download/" + setupTag + "/" + setupFilename;
byte[] setupBytes = [10, 20, 30, 40];
string setupDigest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(setupBytes)).ToLowerInvariant();
string SetupFeed(string name, string url, string digest, long size, bool draft = false) =>
    System.Text.Json.JsonSerializer.Serialize(new[] {
        new { draft, tag_name = setupTag,
            assets = new[] { new { name, browser_download_url = url, digest = "sha256:" + digest, size } } }
    });
GithubReleaseUpdater.ReleaseInfo? PickSetup(string name, string url, string digest, long size, bool draft = false) {
    using var feed = System.Text.Json.JsonDocument.Parse(SetupFeed(name, url, digest, size, draft));
    return GithubReleaseUpdater.SelectUpdate(feed.RootElement);
}
var setupOnly = PickSetup(setupFilename, setupUrl, setupDigest, setupBytes.Length);
var setupCandidate = setupOnly?.Setup ?? throw new Exception("Verified Setup not selected");
Verify(setupOnly?.Url is null && setupCandidate.Url == setupUrl, "Setup does not require the portable ZIP");
Verify(PickSetup("unexpected.exe", setupUrl, setupDigest, setupBytes.Length) is null, "reject unexpected Setup filename");
Verify(PickSetup(setupFilename, setupUrl + "?any=1", setupDigest, setupBytes.Length) is null, "reject non-exact Setup path");
Verify(PickSetup(setupFilename, setupUrl.Replace("github.com", "example.net"), setupDigest, setupBytes.Length) is null, "reject other Setup origin");
Verify(PickSetup(setupFilename, setupUrl, "missing", setupBytes.Length) is null, "reject unverified Setup digest");
Verify(PickSetup(setupFilename, setupUrl, setupDigest, 0) is null, "reject missing Setup size");
Verify(PickSetup(setupFilename, setupUrl, setupDigest, long.MaxValue) is null, "reject oversized Setup asset");
Verify(PickSetup(setupFilename, setupUrl, setupDigest, setupBytes.Length, draft: true) is null, "ignore draft Setup");
await GithubReleaseUpdater.VerifySetupContentAsync(new MemoryStream(setupBytes), setupCandidate, CancellationToken.None);
Verify(true, "accept exact Setup bytes");
foreach (byte[] badSetup in new byte[][] { [10, 20, 30], [10, 20, 30, 41] }) {
    bool rejected = false;
    try { await GithubReleaseUpdater.VerifySetupContentAsync(new MemoryStream(badSetup), setupCandidate, CancellationToken.None); }
    catch (InvalidDataException) { rejected = true; }
    Verify(rejected, "reject truncated or tampered Setup bytes");
}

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

const string proposalOrigin = "https://duckduckgo.com";
const string proposalSource = "https://duckduckgo.com/?q=fixture%20navigation";
const string proposalTarget = "https://example.net/read/1";
Verify(BrowserAddress.DirectLinkProposal(proposalSource, proposalTarget, proposalOrigin, true, false, true) == proposalTarget,
    "a direct external result may be proposed; native confirmation is still required");
Verify(BrowserAddress.DirectLinkProposal("https://example.org/article", proposalTarget, "https://example.org", true, false, true) == proposalTarget,
    "other eligible completed public pages may propose a direct link");
Verify(BrowserAddress.DirectLinkProposal(proposalSource, proposalTarget, proposalOrigin, false, false, true) is null &&
    BrowserAddress.DirectLinkProposal(proposalSource, proposalTarget, proposalOrigin, true, true, true) is null &&
    BrowserAddress.DirectLinkProposal(proposalSource, proposalTarget, proposalOrigin, true, false, false) is null &&
    BrowserAddress.DirectLinkProposal(proposalSource, proposalTarget, "https://example.org", true, false, true) is null,
    "programmatic, redirected, history/reload, and unapproved source requests cannot propose");
foreach (var blocked in new[] {
    "https://example.net/out", "https://example.net/redirect/path", "https://example.net/%72edirect",
    "https://example.net/read?token=sample", "https://example.net/read#part", "https://example.net/account/read",
    "https://name:password@example.net/", "https://@example.net", "https://auth.example.net/",
    "https://example.net:81/", "https://127.0.0.1/", "https://example.test/", "http://example.net/",
    "https://duckduckgo.com/read", "https://example.net/" + new string('a', 256) })
    Verify(BrowserAddress.DirectLinkProposal(proposalSource, blocked, proposalOrigin, true, false, true) is null,
        "do not propose an unsafe, ambiguous, overly long, or same-origin URL");
foreach (var unavailable in new[] { "https://duckduckgo.com/login", "https://access.example.org/",
    "https://example.org/read?token=sample", "https://duckduckgo.com/?q=test&token=sample",
    "https://duckduckgo.com/?q=https%3A%2F%2Fexample.org" })
    Verify(BrowserAddress.DirectLinkProposal(unavailable, proposalTarget,
        new Uri(unavailable).GetLeftPart(UriPartial.Authority), true, false, true) is null,
        "authentication-like or non-resolver query pages cannot propose links");
