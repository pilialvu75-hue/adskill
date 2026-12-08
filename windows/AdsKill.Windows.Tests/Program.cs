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


string externalBefore = "# unchanged é\r\n127.0.0.1 localhost\r\n";
string externalAfter = "192.0.2.3 my-workstation.example\r\n";
string damaged = HostsSections.Enable(externalBefore).Replace(
    ":: ads.tapjoy.com", "# :: ads.tapjoy.com") + externalAfter;
Verify(HostsSections.ConfiguredDomains(damaged).Count == HostsSections.Domains.Length - 1,
    "detect missing IPv6 row outside the four diagnostic samples");
string repaired = HostsSections.Enable(damaged);
Verify(HostsSections.ConfiguredDomains(repaired).Count == HostsSections.Domains.Length,
    "repair restores every required IPv4 and IPv6 pair");
Verify(HostsSections.Disable(repaired) == externalBefore + externalAfter,
    "repair leaves all external rows and their line endings unchanged");
Verify(HostsSections.Enable(repaired) == repaired, "repeated repair makes no changes");
string emptyBlock = HostsSections.StartMarker + "\n" + HostsSections.EndMarker;
Verify(HostsSections.ConfiguredDomains(emptyBlock).Count == 0,
    "markers alone do not count as installed rules");
Verify(HostsSections.ConfiguredDomains(HostsSections.Enable(emptyBlock)).Count == HostsSections.Domains.Length,
    "repair an empty managed section without a trailing newline");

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

Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.2-beta2"), "detect next beta");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.2"), "detect stable");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.3.0-beta1"), "detect newer version");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.2-beta1"), "ignore current");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.1.0"), "ignore obsolete");
Verify(!GithubReleaseUpdater.IsNewer("invalid-v99.0.0"), "reject alien tag");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.0-beta0"), "reject invalid beta");
