using AdsKill.Windows;
using System.Text;

static void Verify(bool ok, string reason)
{
    if (!ok) throw new Exception("FAILED: " + reason);
    Console.WriteLine("PASS: " + reason);
}

const string accessFront = "https://aivexus.pages.dev/protected";
const string accessIdentity = "https://aivexus-pages.cloudflareaccess.com/cdn-cgi/access/login/aivexus.pages.dev";
const string accessWithQuery = accessIdentity + "?synthetic=only-fixture";
Verify(AivexusAccessPolicy.Create(accessFront + "?sensitive=excluded") is null
    && AivexusAccessPolicy.Create(accessIdentity) is null, "managed Access requires a clean exact AIVEXUS entry");
var accessPolicy = AivexusAccessPolicy.Create(accessFront)!;
Verify(!accessPolicy.AdmitTopLevel(accessWithQuery, 1, true, false)
    && accessPolicy.AdmitTopLevel(accessFront, 1, false, true), "Access only begins from explicit AIVEXUS navigation");
Verify(!accessPolicy.AdmitTopLevel(accessWithQuery, 2, true, false)
    && !accessPolicy.AdmitTopLevel(accessWithQuery, 1, false, true)
    && !accessPolicy.AdmitTopLevel(accessWithQuery.Replace(".com/", ".com.example.org/"), 1, true, false)
    && accessPolicy.AdmitTopLevel(accessWithQuery, 1, true, false), "same browser-owned chain, exact identity only");
Verify(!accessPolicy.AdmitTopLevel(accessIdentity, 2, false, true), "no interaction before successful identity commit");
accessPolicy.OnTopLevelComplete(1, true, accessWithQuery);
Verify(!accessPolicy.AdmitTopLevel(accessIdentity, 2, false, false)
    && accessPolicy.AdmitTopLevel(accessIdentity, 2, false, true), "identity continuation requires native user gesture");
Verify(!accessPolicy.AdmitTopLevel(accessFront, 3, true, false)
    && !accessPolicy.AdmitTopLevel(accessFront + "?other=1", 2, true, false)
    && !accessPolicy.AdmitTopLevel("http://aivexus.pages.dev/protected", 2, true, false)
    && accessPolicy.AdmitTopLevel(accessFront, 2, true, false), "only exact HTTPS return on the admitted interaction chain");
accessPolicy.OnTopLevelComplete(2, true, accessFront);
Verify(!accessPolicy.AdmitTopLevel(accessIdentity, 4, false, true), "completed managed flow cannot be replayed");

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
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.2-beta1"), "ignore current");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.1.0"), "ignore obsolete");
Verify(!GithubReleaseUpdater.IsNewer("invalid-v99.0.0"), "reject alien tag");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.0-beta0"), "reject invalid beta");

var testPath = Path.Combine(Path.GetTempPath(), "adskill-" + Guid.NewGuid(), "sites.txt");
try {
    var sites = new SavedSites(testPath);
    Verify(sites.Read().Count == 0, "missing favorites is empty");
    Verify(sites.Save("https://example.com/news"), "save HTTPS home");
    Verify(!sites.Save("https://EXAMPLE.COM/other"), "deduplicate home");
    Verify(!sites.Save("https://example.com/share?token=sample"), "reject sensitive query");
    Verify(!sites.Save("https://name:secret@example.com/"), "reject credentials");
    Verify(!sites.Save("http://example.com/"), "reject HTTP");
    Verify(!sites.Save("https://example.com:444/"), "reject nonstandard port");
    Verify(!sites.Save("https://example.com/#fragment"), "reject fragment");
    Verify(!sites.Save("https://127.0.0.1/"), "reject literal address");
    Verify(!sites.Save("https://sample.onion/"), "reject onion");
    Verify(new SavedSites(testPath).Read().SequenceEqual(new [] {"https://example.com/"}), "persist only exact home");
    Verify(sites.Remove("https://example.com/") && sites.Read().Count == 0, "remove saved site");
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
