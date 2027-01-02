using AdsKill.Windows;
using System.Text;

static void Verify(bool ok, string reason)
{
    if (!ok) throw new Exception("FAILED: " + reason);
    Console.WriteLine("PASS: " + reason);
}

if(args.Length>0) {FavoriteCatalogRaceTests.Worker(args);return;}

BrowserChromePaletteTests.Run(Verify);

BrowserOwnerHistoryTests.Run(Verify);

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


var reportSession = Guid.Parse("12345678-1234-4abc-8def-123456789abc");
var diagnostics = new AdsDiagnosticReport();
diagnostics.Add(new(AdsDiagnosticEventKind.HOSTS_CHECK_STARTED));
diagnostics.Add(new(AdsDiagnosticEventKind.HOSTS_DNS_COMPLETED, 4, 2, 1, 1));
var exportedReport = diagnostics.Export("0.2.3-beta17+0123456789abcdef", reportSession);
Verify(exportedReport == "{\"schema\":\"aivexus.adskill.diagnostics.report.v1\",\"producer\":\"adskill\","
    + "\"platform\":\"windows\",\"version\":\"0.2.3-beta17\",\"session\":\"" + reportSession.ToString("D") + "\","
    + "\"events\":[{\"sequence\":1,\"event\":\"HOSTS_CHECK_STARTED\"},"
    + "{\"sequence\":2,\"event\":\"HOSTS_DNS_COMPLETED\",\"configured\":4,\"blocked\":2,\"bypassed\":1,\"unavailable\":1}]}\n",
    "deterministic diagnostic report strips source suffix and includes only aggregate counts");
foreach (var bad in new[]
{
    new AdsDiagnosticEvent((AdsDiagnosticEventKind)999),
    new AdsDiagnosticEvent(AdsDiagnosticEventKind.HOSTS_INCOMPLETE, 4),
    new AdsDiagnosticEvent(AdsDiagnosticEventKind.HOSTS_DNS_COMPLETED, 4, 4, 1, 0),
    new AdsDiagnosticEvent(AdsDiagnosticEventKind.HOSTS_DISABLED, 1)
})
{
    try { diagnostics.Add(bad); throw new InvalidOperationException("Invalid event accepted"); }
    catch (ArgumentException) { }
}
foreach (var invalidVersion in new[] { "https://private.example", "0.2.3-beta17+private", "0.2.3-beta17\n" })
{
    try { diagnostics.Export(invalidVersion, reportSession); throw new InvalidOperationException("Invalid version accepted"); }
    catch (ArgumentException) { }
}
try { diagnostics.Export("0.2.3-beta17", Guid.Empty); throw new InvalidOperationException("Invalid session accepted"); }
catch (ArgumentException) { }
try { new AdsDiagnosticReport().Export("0.2.3-beta17", reportSession); throw new Exception("Empty report accepted"); }
catch (InvalidOperationException) { }
for (int i = 0; i < 60; i++) diagnostics.Add(new(AdsDiagnosticEventKind.HOSTS_CANCELLED));
var bounded = diagnostics.Export("0.2.3-beta17", reportSession);
using (var document = System.Text.Json.JsonDocument.Parse(bounded))
{
    var events = document.RootElement.GetProperty("events");
    Verify(events.GetArrayLength() == AdsDiagnosticReport.Capacity &&
        events[0].GetProperty("event").GetString() == "HOSTS_CANCELLED" &&
        events[47].GetProperty("sequence").GetInt32() == 48, "bounded diagnostic export");
}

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

Verify(GithubReleaseUpdater.DisplayVersion("0.2.3-beta9+044038c97d090c23626327f15fe942a93ccffcba") == "0.2.3 beta 9",
    "installed beta9 label derives from real assembly version without commit metadata");
Verify(GithubReleaseUpdater.DisplayVersion("0.2.3-beta10+next") == "0.2.3 beta 10",
    "future beta automatically gets its own visible version");
Verify(GithubReleaseUpdater.DisplayVersion("0.2.3-beta11+next") == "0.2.3 beta 11",
    "installed beta11 visible version matches assembly");
Verify(GithubReleaseUpdater.DisplayVersion("0.2.3-beta12+next") == "0.2.3 beta 12",
    "installed beta12 visible version matches assembly");
Verify(GithubReleaseUpdater.DisplayVersion("0.2.3-beta13+next") == "0.2.3 beta 13",
    "installed beta13 visible version matches assembly");
Verify(GithubReleaseUpdater.DisplayVersion("0.2.3-beta14+next") == "0.2.3 beta 14",
    "installed beta14 visible version matches assembly");
Verify(GithubReleaseUpdater.DisplayVersion("0.2.3-beta15+next") == "0.2.3 beta 15",
    "installed beta15 visible version matches assembly");
Verify(GithubReleaseUpdater.DisplayVersion("0.2.3-beta16+next") == "0.2.3 beta 16",
    "installed beta16 visible version matches assembly");
Verify(GithubReleaseUpdater.DisplayVersion("0.2.3-beta17+next") == "0.2.3 beta 17",
    "installed beta17 visible version matches assembly");
Verify(GithubReleaseUpdater.DisplayVersion("0.2.3-beta18+next") == "0.2.3 beta 18",
    "installed beta18 visible version matches assembly");
Verify(GithubReleaseUpdater.DisplayVersion("0.2.3-beta19+next") == "0.2.3 beta 19",
    "installed beta19 visible version matches assembly");
Verify(GithubReleaseUpdater.DisplayVersion("0.2.3-beta20+next") == "0.2.3 beta 20",
    "installed beta20 visible version matches assembly");
Verify(GithubReleaseUpdater.DisplayVersion("0.2.3-beta21+next") == "0.2.3 beta 21",
    "installed beta21 visible version matches assembly");
Verify(GithubReleaseUpdater.DisplayVersion("0.2.3-beta22+next") == "0.2.3 beta 22",
    "installed beta22 visible version matches assembly");
Verify(GithubReleaseUpdater.DisplayVersion("0.2.3-beta23+next") == "0.2.3 beta 23",
    "installed beta23 visible version matches assembly");
Verify(GithubReleaseUpdater.DisplayVersion("0.2.3-beta24+next") == "0.2.3 beta 24",
    "installed beta24 visible version matches assembly");
Verify(GithubReleaseUpdater.DisplayVersion("0.2.3-beta25+next") == "0.2.3 beta 25",
    "installed beta25 visible version matches assembly");
Verify(GithubReleaseUpdater.DisplayVersion("0.2.3-beta26+next") == "0.2.3 beta 26",
    "installed beta26 visible version matches assembly");
Verify(GithubReleaseUpdater.DisplayVersion("0.2.3-beta27+next") == "0.2.3 beta 27",
    "installed beta27 visible version matches assembly");
Verify(GithubReleaseUpdater.DisplayVersion("0.2.3-beta28+next") == "0.2.3 beta 28",
    "installed beta28 visible version matches assembly");
Verify(GithubReleaseUpdater.DisplayVersion("0.2.3-beta29+next") == "0.2.3 beta 29",
    "installed beta29 visible version matches assembly");
Verify(GithubReleaseUpdater.DisplayVersion("0.2.3-beta30+next") == "0.2.3 beta 30",
    "installed beta30 visible version matches assembly");
Verify(GithubReleaseUpdater.DisplayVersion("0.2.3-beta31+next") == "0.2.3 beta 31",
    "installed beta31 visible version matches assembly");
Verify(GithubReleaseUpdater.DisplayVersion("0.2.3-beta32+next") == "0.2.3 beta 32",
    "installed beta32 visible version matches assembly");
Verify(GithubReleaseUpdater.DisplayVersion("0.2.3-beta33+next") == "0.2.3 beta 33",
    "installed beta33 visible version matches assembly");
Verify(GithubReleaseUpdater.DisplayVersion("0.2.3-beta34+next") == "0.2.3 beta 34",
    "installed beta34 visible version matches assembly");
Verify(GithubReleaseUpdater.DisplayVersion("0.2.3-beta35+next") == "0.2.3 beta 35",
    "installed beta35 visible version matches assembly");
Verify(GithubReleaseUpdater.DisplayVersion("0.2.3-beta36+next") == "0.2.3 beta 36",
    "candidate beta36 visible version matches assembly");
Verify(GithubReleaseUpdater.DisplayVersion("0.2.3") == "0.2.3",
    "stable product label does not claim a beta");
Verify(GithubReleaseUpdater.DisplayVersion(null) == "versione non disponibile"
    && GithubReleaseUpdater.DisplayVersion("invalid") == "versione non disponibile",
    "invalid version does not claim an arbitrary installed beta");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.1-beta2", "adskill-windows-v0.2.1-beta1"), "detect next beta");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.1", "adskill-windows-v0.2.1-beta1"), "detect stable");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.2-beta1", "adskill-windows-v0.2.1-beta1"), "legacy accepts new build");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta36"), "ignore current beta36");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta35"), "never downgrade to beta35");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta36", "adskill-windows-v0.2.3-beta35"), "installed beta35 discovers candidate beta36");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta34"), "never downgrade to beta34");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta35", "adskill-windows-v0.2.3-beta34"), "installed beta34 discovers candidate beta35");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta33"), "never downgrade to beta33");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta34", "adskill-windows-v0.2.3-beta33"), "installed beta33 discovers candidate beta34");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta32"), "never downgrade to beta32");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta33", "adskill-windows-v0.2.3-beta32"), "installed beta32 discovers candidate beta33");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta31"), "never downgrade to beta31");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta32", "adskill-windows-v0.2.3-beta31"), "installed beta31 discovers candidate beta32");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta30"), "never downgrade to beta30");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta31", "adskill-windows-v0.2.3-beta30"), "installed beta30 discovers candidate beta31");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta29"), "never downgrade to beta29");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta30", "adskill-windows-v0.2.3-beta29"), "installed beta29 discovers candidate beta30");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta28"), "never downgrade to beta28");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta29", "adskill-windows-v0.2.3-beta28"), "installed beta28 discovers candidate beta29");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta27"), "never downgrade to beta27");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta28", "adskill-windows-v0.2.3-beta27"), "installed beta27 discovers candidate beta28");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta26"), "never downgrade to beta26");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta27", "adskill-windows-v0.2.3-beta26"), "installed beta26 discovers candidate beta27");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta25"), "never downgrade to beta25");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta26", "adskill-windows-v0.2.3-beta25"), "installed beta25 discovers candidate beta26");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta24"), "never downgrade to beta24");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta25", "adskill-windows-v0.2.3-beta24"), "installed beta24 discovers candidate beta25");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta23"), "never downgrade to beta23");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta24", "adskill-windows-v0.2.3-beta23"), "installed beta23 discovers candidate beta24");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta22"), "never downgrade to beta22");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta23", "adskill-windows-v0.2.3-beta22"), "installed beta22 discovers candidate beta23");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta21"), "never downgrade to beta21");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta22", "adskill-windows-v0.2.3-beta21"), "installed beta21 discovers candidate beta22");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta20"), "never downgrade to beta20");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta21", "adskill-windows-v0.2.3-beta20"), "installed beta20 discovers candidate beta21");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta19"), "never downgrade to beta19");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta20", "adskill-windows-v0.2.3-beta19"), "installed beta19 discovers candidate beta20");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta18"), "never downgrade to beta18");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta19", "adskill-windows-v0.2.3-beta18"), "installed beta18 discovers candidate beta19");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta17"), "never downgrade to beta17");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta18", "adskill-windows-v0.2.3-beta17"), "installed beta17 discovers candidate beta18");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta16"), "never downgrade to beta16");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta17", "adskill-windows-v0.2.3-beta16"), "installed beta16 discovers candidate beta17");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta15"), "never downgrade to beta15");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta16", "adskill-windows-v0.2.3-beta15"), "installed beta15 discovers candidate beta16");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta14"), "never downgrade to beta14");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta15", "adskill-windows-v0.2.3-beta14"), "installed beta14 discovers candidate beta15");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta13"), "never downgrade to beta13");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta14", "adskill-windows-v0.2.3-beta13"), "installed beta13 discovers candidate beta14");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta12"), "never downgrade to beta12");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta13", "adskill-windows-v0.2.3-beta12"), "installed beta12 discovers candidate beta13");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta11"), "never downgrade to beta11");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta12", "adskill-windows-v0.2.3-beta11"), "installed beta11 discovers candidate beta12");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta10"), "never downgrade to beta10");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta11", "adskill-windows-v0.2.3-beta10"), "installed beta10 discovers candidate beta11");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta9"), "never downgrade to beta9");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta10", "adskill-windows-v0.2.3-beta9"), "installed beta9 discovers candidate beta10");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta8"), "never downgrade to beta8");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta9", "adskill-windows-v0.2.3-beta8"), "installed beta8 discovers candidate beta9");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta7"), "never downgrade to beta7");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta8", "adskill-windows-v0.2.3-beta7"), "installed beta7 discovers candidate beta8");
Verify(!GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta6"), "never downgrade to beta6");
Verify(GithubReleaseUpdater.IsNewer("adskill-windows-v0.2.3-beta7", "adskill-windows-v0.2.3-beta6"), "installed beta6 discovers candidate beta7");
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
    "https://github.com/pilialvu75-hue/adskill/releases/tag/adskill-windows-v0.2.3-beta36",
    "Setup opens the official release for the installed version even without an update");
Verify(GithubReleaseUpdater.GetSetupReleasePage("adskill-windows-v0.2.3-beta37")?.AbsoluteUri ==
    "https://github.com/pilialvu75-hue/adskill/releases/tag/adskill-windows-v0.2.3-beta37",
    "Setup uses the official release page for a detected update");
foreach (var invalidSetupTag in new[] { "https://example.net", "adskill-windows-v0.2.3-beta6/../x",
    "adskill-windows-v0.2.3-beta4\n", "adskill-windows-v0.2.3-beta6?x=y", "adskill-windows-v0.2.3-beta0" })
    Verify(GithubReleaseUpdater.GetSetupReleasePage(invalidSetupTag) is null, "reject malformed Setup tag");

const string setupTag = "adskill-windows-v0.2.3-beta37";
const string setupFilename = "AdsKill-Windows-v0.2.3-beta37-win-x64-Setup.exe";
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

Verify(OrdinaryBrowserAddress.TryAddress("https://identity.example.net/login?state=synthetic#return",out var ordinaryAuth)&&
    OrdinaryBrowserAddress.Denial(ordinaryAuth!.AbsoluteUri) is null&&OrdinaryBrowserAddress.TrySubmit("reader.example.net/#chapter",out var ordinaryFragment)&&
    ordinaryFragment!.Fragment=="#chapter"&&OrdinaryBrowserAddress.FrameAllowed("about:blank"),
    "Ordinary lane permits public HTTPS cross-origin callback, fragment and blank frame");
foreach(var denied in new[]{"http://example.net/","https://127.0.0.1/","https://[::1]/","https://foo.local/","https://foo.internal/",
    "https://foo.home.arpa/","https://foo.onion/","https://foo.example/","https://user@example.net/","https://example.net:444/",
    "file:///C:/Windows/","mailto:qa@example.invalid","data:text/html,test","https://accounts.google.com/login?state=synthetic"}) {
    Verify(OrdinaryBrowserAddress.Denial(denied) is not null&&!OrdinaryBrowserAddress.FrameAllowed(denied),"Ordinary lane retains unsafe URI and Google embedded OAuth refusal");
}
Verify(OrdinaryBrowserAddress.Denial("https://example.org/public?state=synthetic")==null&&
    BrowserAddress.NavigationDenial("https://example.org/public?state=synthetic","https://example.net",true)!=null&&
    SavedSites.Page("https://example.org/public?state=synthetic")==null,
    "Compatibility URI permission does not broaden protected origin or bookmark authority");
Verify(BrowserAddress.TryAddress("https://example.com/watch?v=fixture", out var video)
    && BrowserAddress.Origin(video!) == "https://example.com", "HTTPS video address and exact origin");
Verify(!BrowserAddress.TryAddress("HTTP://example.com/", out _), "deny non-TLS");
Verify(!BrowserAddress.TryAddress("https://user@example.com/", out _), "deny user-info");
Verify(!BrowserAddress.TryAddress("https://example.com:444/", out _), "deny nonstandard port");
Verify(!BrowserAddress.TryAddress("file:///C:/Windows/", out _), "deny local files");
Verify(!BrowserAddress.TryAddress("https://example.onion/", out _), "deny Tor addresses in WebView2");
Verify(BrowserAddress.TryAddress("https://access.example.org/login", out var access)
    && BrowserAddress.Origin(access!) != BrowserAddress.Origin(video!), "different auth origin is not approved by current page");


// Browser-owned same-document source changes (e.g. SPA pushState) have no
// new document completion. They update native presentation but never grant
// a different origin, a navigation, a favorite or a new document.
const string spaOrigin = "https://example.net";
const string spaSearch = "https://example.net/results?q=fixture";
const string spaVideo = "https://example.net/watch?v=fixture";
const string spaNext = "https://example.net/watch?v=another";
var display = new BrowserAddressDisplay();
string displayed = display.SetNavigatedAddress("typed search", spaSearch);
Verify(displayed == spaSearch, "explicit submission shows the normalized address");
Verify(display.SourceChanged(displayed, spaVideo, spaOrigin, false, false) == spaSearch,
    "uncompleted document's same-document callback cannot replace the submitted address");
display.MarkCompleted();
displayed = display.SourceChanged(displayed, spaVideo, spaOrigin, false, false);
Verify(displayed == spaVideo, "completed document's same-document route updates the address");
displayed = display.SourceChanged(displayed, spaNext, spaOrigin, false, false);
Verify(displayed == spaNext, "successive same-document changes keep the address current");
displayed = display.SourceChanged(displayed, spaSearch, spaOrigin, false, false);
Verify(displayed == spaSearch, "same-document history back restores the address");
const string ownerDraft = "my next search";
display.AddressEdited(ownerDraft);
displayed = display.SourceChanged(ownerDraft, spaVideo, spaOrigin, false, false);
Verify(displayed == ownerDraft, "SPA route preserves an unsent typed draft");
displayed = display.SourceChanged(displayed, spaNext, spaOrigin, false, false);
Verify(displayed == ownerDraft, "second SPA route still preserves the draft");
display.AddressEdited("");
Verify(display.SourceChanged("", spaSearch, spaOrigin, false, false) == "",
    "explicitly cleared unsent field stays empty");
displayed = display.SetNavigatedAddress(ownerDraft, spaSearch);
display.MarkCompleted();
foreach (string denied in new[] {
    "https://example.org/watch?v=fixture", "http://example.net/watch?v=fixture",
    "https://user@example.net/watch?v=fixture", "https://example.net:444/next",
    "https://example.net/watch#fragment", "file:///C:/test.html"
}) Verify(display.SourceChanged(displayed, denied, spaOrigin, false, false) == displayed,
    "invalid or differently originated source cannot alter native display");
Verify(display.SourceChanged(displayed, spaVideo, null, false, false) == displayed
    && display.SourceChanged(displayed, spaVideo, spaOrigin, false, true) == displayed,
    "missing approval or blank page cannot adopt the source");
Verify(display.SourceChanged(displayed, spaVideo, spaOrigin, true, false) == displayed
    && display.SourceChanged(displayed, spaVideo, spaOrigin, false, false) == displayed,
    "new document waits for successful completion and disarms SPA callbacks");
displayed = display.SetNavigatedAddress(displayed, spaVideo, preserveDraft: true);
display.MarkCompleted();
Verify(displayed == spaVideo &&
    display.SourceChanged(displayed, spaNext, spaOrigin, false, false) == spaNext,
    "the latest successful normal navigation re-arms display updates");
display.BeginDocument();
displayed = display.SetNavigatedAddress("new submission", spaSearch);
Verify(display.SourceChanged(displayed, spaVideo, spaOrigin, false, false) == spaSearch,
    "old same-document callback cannot overwrite a newer explicit submission");
display.AddressEdited(ownerDraft);
Verify(display.SetNavigatedAddress(ownerDraft, spaVideo, preserveDraft: true) == ownerDraft,
    "asynchronous full-document completion still preserves beta11 draft");
Verify(SavedSites.Page(spaVideo) is null && SavedSites.Page(spaNext) is null,
    "query-bearing SPA routes remain ineligible for saving");


// The draft text can coincide with a later renderer route. That coincidence
// must not silently transfer the draft back to renderer ownership.
var collision = new BrowserAddressDisplay();
string collisionShown = collision.SetNavigatedAddress("explicit", spaSearch);
collision.MarkCompleted();
collision.AddressEdited(spaVideo);
collisionShown = collision.SourceChanged(spaVideo, spaVideo, spaOrigin, false, false);
Verify(collisionShown == spaVideo, "typed B remains an unsent draft when renderer reaches B");
collisionShown = collision.SourceChanged(collisionShown, spaNext, spaOrigin, false, false);
Verify(collisionShown == spaVideo, "typed B still survives subsequent renderer route C");
collision.AddressEdited("");
collisionShown = collision.SourceChanged("", spaSearch, spaOrigin, false, false);
Verify(collisionShown == "", "clearing a sticky draft keeps the unsent field empty");
collision.AddressEdited(spaSearch);
collisionShown = collision.SourceChanged(spaSearch, spaVideo, spaOrigin, false, false);
Verify(collisionShown == spaVideo, "actual user undo to current source relinquishes the draft");
collision.AddressEdited(spaNext);
collision.BeginDocument();
collisionShown = collision.SetNavigatedAddress(spaNext, spaNext);
collision.MarkCompleted();
Verify(collisionShown == spaNext &&
    collision.SourceChanged(collisionShown, spaSearch, spaOrigin, false, false) == spaSearch,
    "explicit submission clears sticky draft ownership");
collision.AddressEdited(ownerDraft);
collision.BeginDocument();
Verify(collision.SetNavigatedAddress(ownerDraft, spaNext, preserveDraft: true) == ownerDraft,
    "begin and completion callbacks never clear a genuinely unsent draft");

// No network: simulate a top-level allowed navigation followed by an
// origin-changing redirect on the same NavigationId. The security decision
// stays identical while the final status identifies the policy cancellation.
const string approvedTestOrigin = "https://example.com";
Verify(BrowserAddress.NavigationDenial("https://example.com/next", approvedTestOrigin, true) is null,
    "same-origin HTTPS redirect retains approval");
var redirectDenial = BrowserAddress.NavigationDenial("https://www.example.com/next",
    approvedTestOrigin, true);
Verify(redirectDenial is not null && redirectDenial.Contains("Reindirizzamento esterno bloccato"),
    "origin-changing redirect is still blocked with specific reason");
Verify(BrowserAddress.NavigationDenial("http://example.com/next", approvedTestOrigin, true) is not null,
    "redirect to non-HTTPS stays blocked");
Verify(BrowserAddress.NavigationDenial("https://example.org/next", approvedTestOrigin, false) is not null
    && BrowserAddress.NavigationDenial("https://example.com/next", null, false) is not null,
    "new origin or missing approval stays blocked");

var navigationStatus = new BrowserNavigationStatus();
navigationStatus.Begin(7, null);
navigationStatus.Begin(7, redirectDenial);
Verify(navigationStatus.Complete(7, false, "OperationCanceled") == redirectDenial,
    "asynchronous completion preserves the redirect denial reason");
Verify(navigationStatus.Complete(7, false, "OperationCanceled") is null,
    "duplicate completion cannot overwrite a status");
navigationStatus.Begin(8, null);
navigationStatus.Begin(9, null);
Verify(navigationStatus.Complete(8, false, "OperationCanceled") is null,
    "old navigation completion cannot overwrite a newer status");
var transportFailure = navigationStatus.Complete(9, false, "HostNameNotResolved");
Verify(transportFailure is not null && transportFailure.Contains("HostNameNotResolved")
    && !transportFailure.Contains("https://") && !transportFailure.Contains("example.com"),
    "transport failure exposes only the WebErrorStatus category, never an address");
navigationStatus.Begin(10, null);
Verify(navigationStatus.Complete(10, true, "Unknown") == "Pagina HTTPS",
    "approved navigation success keeps the existing status");
navigationStatus.Begin(11, redirectDenial);
navigationStatus.Reset();
Verify(navigationStatus.Complete(11, false, "OperationCanceled") is null,
    "new explicit address resets old cancellation state");

// Ordinary local bookmark/reopen presentation never converts a failed
// transport, renderer route, or unverified cache hit to an audit receipt.
FavoriteProgressTests.Run(Verify);
BookmarkNamesTests.Run(Verify);
FavoriteCatalogRaceTests.Run(Verify);
var normalDoc = new BrowserNormalDocument();
const string normalOrigin = "https://example.net";
const string normalPage = "https://example.net/chapter/954";
const string nextChapter = "https://example.net/chapter/955";
normalDoc.Begin(200,normalPage,normalOrigin,false);
Verify(normalDoc.Complete(200,normalPage,normalOrigin,true,200,false)==BrowserNormalDocument.Evidence.FullHttp,
    "normal current exact 2xx document verified");
normalDoc.Begin(201,normalPage,normalOrigin,true);
Verify(normalDoc.Complete(201,normalPage,normalOrigin,true,0,false)==BrowserNormalDocument.Evidence.KnownHistory,
    "exact previously verified native history may restore bookmark after successful zero HTTP");
normalDoc.Begin(202,normalPage,normalOrigin,true);
Verify(normalDoc.Complete(202,normalPage,normalOrigin,true,304,false)==BrowserNormalDocument.Evidence.KnownHistory,
    "same exact verified history may restore revalidated cache");
normalDoc.Begin(203,nextChapter,normalOrigin,true);
Verify(normalDoc.Complete(203,nextChapter,normalOrigin,true,0,false)==BrowserNormalDocument.Evidence.None,
    "unknown zero HTTP history cannot admit bookmark");
normalDoc.Begin(204,normalPage,normalOrigin,false);
Verify(normalDoc.Complete(204,normalPage,normalOrigin,true,0,false)==BrowserNormalDocument.Evidence.None,
    "non-history no-response cannot restore prior bookmark");
normalDoc.Begin(205,nextChapter,normalOrigin,false);
normalDoc.ContentLoading(205,nextChapter,normalOrigin,false);
normalDoc.DomLoaded(205,nextChapter,normalOrigin);
Verify(normalDoc.Complete(205,nextChapter,normalOrigin,false,200,true)==BrowserNormalDocument.Evidence.PartialHttp,
    "ConnectionAborted after exact non-error DOM and 2xx is visible partial page, not full success");
normalDoc.Begin(206,nextChapter,normalOrigin,true);
Verify(normalDoc.Complete(206,nextChapter,normalOrigin,true,0,false)==BrowserNormalDocument.Evidence.None,
    "partial page never becomes previously fully verified history authority");
normalDoc.Begin(207,nextChapter,normalOrigin,false);
normalDoc.ContentLoading(207,nextChapter,normalOrigin,true);
normalDoc.DomLoaded(207,nextChapter,normalOrigin);
Verify(normalDoc.Complete(207,nextChapter,normalOrigin,false,200,true)==BrowserNormalDocument.Evidence.None,
    "native error page never admitted despite 2xx and DOM event");
normalDoc.Begin(208,nextChapter,normalOrigin,false);
normalDoc.ContentLoading(208,nextChapter,normalOrigin,false);
normalDoc.DomLoaded(207,nextChapter,normalOrigin);
Verify(normalDoc.Complete(208,nextChapter,normalOrigin,false,200,true)==BrowserNormalDocument.Evidence.None,
    "stale DOM event cannot prove partial current document");
normalDoc.Begin(209,nextChapter,normalOrigin,false);
normalDoc.ContentLoading(209,nextChapter,normalOrigin,false);
normalDoc.DomLoaded(209,nextChapter,normalOrigin);
Verify(normalDoc.Complete(209,nextChapter,normalOrigin,false,404,true)==BrowserNormalDocument.Evidence.None,
    "HTTP error never admitted as partial visible result");
normalDoc.Begin(210,nextChapter,normalOrigin,false);
normalDoc.ContentLoading(210,nextChapter,normalOrigin,false);
normalDoc.DomLoaded(210,nextChapter,normalOrigin);
Verify(normalDoc.Complete(210,nextChapter,normalOrigin,false,200,false)==BrowserNormalDocument.Evidence.None,
    "unrelated transport error never treated as visible partial page");
normalDoc.Begin(211,nextChapter,normalOrigin,false);
normalDoc.ContentLoading(211,nextChapter,normalOrigin,false);
normalDoc.DomLoaded(211,nextChapter,normalOrigin);
Verify(normalDoc.Complete(212,nextChapter,normalOrigin,true,200,false)==BrowserNormalDocument.Evidence.None &&
    normalDoc.Complete(211,normalPage,normalOrigin,true,200,false)==BrowserNormalDocument.Evidence.None,
    "wrong navigation ID or actual source cannot adopt bookmark or consume unrelated receipt");
normalDoc.Begin(213,nextChapter,normalOrigin,false);
normalDoc.ContentLoading(213,nextChapter,normalOrigin,false);
normalDoc.DomLoaded(213,nextChapter,normalOrigin);
Verify(normalDoc.Complete(213,nextChapter,"https://other.example.net",false,200,true)==BrowserNormalDocument.Evidence.None,
    "origin change revokes exact partial page proof");
normalDoc.Begin(215,normalPage,normalOrigin,false);
normalDoc.ContentLoading(215,normalPage,normalOrigin,false);
normalDoc.DomLoaded(215,normalPage,normalOrigin);
normalDoc.Begin(216,nextChapter,normalOrigin,false);
Verify(normalDoc.Complete(215,normalPage,normalOrigin,false,200,true)==BrowserNormalDocument.Evidence.None &&
    normalDoc.Complete(216,nextChapter,normalOrigin,false,200,true)==BrowserNormalDocument.Evidence.None,
    "new admitted top-level document invalidates all stale partial proofs");
normalDoc.Begin(217,nextChapter,normalOrigin,false);
Verify(normalDoc.Complete(217,nextChapter,normalOrigin,false,0,false)==BrowserNormalDocument.Evidence.None,
    "failed network without a response never admits local bookmark/reopen");
normalDoc.Reset(forgetKnown:true);
normalDoc.Begin(214,normalPage,normalOrigin,true);
Verify(normalDoc.Complete(214,normalPage,normalOrigin,true,0,false)==BrowserNormalDocument.Evidence.None,
    "explicit origin reset forgets previously known pages");
// A native navigation action intentionally abandons the current draft;
// later newly typed text still belongs to the owner.
var nativeHistoryDisplay = new BrowserAddressDisplay();
nativeHistoryDisplay.SetNavigatedAddress("",normalPage);
nativeHistoryDisplay.AddressEdited("");
Verify(nativeHistoryDisplay.SetNavigatedAddress("",normalPage)==normalPage,
    "native history selection abandons a previously cleared field");
nativeHistoryDisplay.BeginDocument();
nativeHistoryDisplay.AddressEdited("new unsent draft");
Verify(nativeHistoryDisplay.SetNavigatedAddress("new unsent draft",nextChapter,preserveDraft:true)=="new unsent draft",
    "after native history selection a newly typed draft still survives completion");

// Explicit redirect offers do not authorize any network request. They only
// bind a single native address action and a denied top-level redirect.
const string redirectSource = "https://example.net/start";
const string redirectOrigin = "https://example.net";
const string redirectFinal = "https://example.org/canonical-final";
Verify(BrowserAddress.RedirectProposal(redirectSource, redirectFinal, redirectOrigin) == redirectFinal,
    "eligible explicit public redirect can propose exact final address only");
foreach (string deniedTarget in new[] {
    "http://example.org/canonical-final", "https://example.org/account/private",
    "https://example.org/canonical-final?token=sample", "https://example.org/go",
    "https://user@example.org/canonical-final", "https://example.org:444/canonical-final",
    "https://example.net/other", "https://example.local/other", "https://example.test/other",
    "https://example.org/canonical%2Dfinal"
}) Verify(BrowserAddress.RedirectProposal(redirectSource, deniedTarget, redirectOrigin) is null,
    "no unsafe, private, ambiguous or same-origin redirect offer");
Verify(BrowserAddress.RedirectProposal("https://example.net/start?token=sample", redirectFinal, redirectOrigin) is null
    && BrowserAddress.RedirectProposal("https://example.net/login", redirectFinal, redirectOrigin) is null
    && BrowserAddress.RedirectProposal(redirectSource, redirectFinal, null) is null,
    "no private source or missing approval can propose a redirect");

var redirectTracker = new ExplicitRedirectNavigation();
void BeginRedirect(ulong id) {
    redirectTracker.BeginExplicit(redirectSource);
    redirectTracker.Observe(id, redirectSource, redirectOrigin, false, true, false, true);
}
BeginRedirect(21);
redirectTracker.Observe(21, redirectFinal, redirectOrigin, true, true, true, true);
var offer = redirectTracker.Complete(21, false, true);
Verify(offer is not null && redirectTracker.IsCurrent(offer, redirectSource, redirectOrigin),
    "blocked matching top-level explicit redirect can be offered after OperationCanceled");
Verify(offer is not null && !redirectTracker.IsCurrent(offer, redirectFinal, redirectOrigin)
    && !redirectTracker.IsCurrent(offer, redirectSource, "https://example.org"),
    "offer is bound to the exact source address and origin");
if (offer is not null) redirectTracker.Discard(offer);
redirectTracker.Observe(22, redirectFinal, "https://example.org", false, true, false, true);
redirectTracker.Observe(22, "https://example.net/chain-end", "https://example.org", true, true, true, true);
Verify(redirectTracker.Complete(22, false, true) is null,
    "fresh accepted hop without a new explicit token cannot offer a second redirect");
BeginRedirect(23);
redirectTracker.Observe(24, redirectFinal, redirectOrigin, true, true, true, true);
Verify(redirectTracker.Complete(24, false, true) is null, "renderer or stale NavigationId cannot propose");
BeginRedirect(25);
redirectTracker.Observe(25, redirectFinal, redirectOrigin, true, true, true, false);
Verify(redirectTracker.Complete(25, false, true) is null, "background tab cannot propose");
BeginRedirect(26);
redirectTracker.Observe(26, redirectFinal, redirectOrigin, true, false, true, true);
Verify(redirectTracker.Complete(26, false, true) is null, "non-document redirect cannot propose");
BeginRedirect(27);
redirectTracker.Observe(27, redirectFinal, redirectOrigin, false, true, true, true);
Verify(redirectTracker.Complete(27, false, true) is null, "nonredirected renderer attempt cannot propose");
BeginRedirect(28);
redirectTracker.Observe(28, redirectFinal, redirectOrigin, true, true, true, true);
redirectTracker.InvalidateAddress("https://example.net/changed");
Verify(redirectTracker.Complete(28, false, true) is null, "edited source cancels redirect offer");
BeginRedirect(29);
redirectTracker.Observe(29, redirectFinal, redirectOrigin, true, true, true, true);
Verify(redirectTracker.Complete(29, false, false) is null, "noncancellation error cannot produce offer");
BeginRedirect(30);
Verify(redirectTracker.Complete(30, true, false) is null, "completed initial document consumes opportunity");
redirectTracker.Observe(31, redirectFinal, redirectOrigin, true, true, true, true);
Verify(redirectTracker.Complete(31, false, true) is null, "ordinary later document redirect cannot reuse token");
BeginRedirect(32);
redirectTracker.Observe(32, "https://example.net/same-origin", redirectOrigin, true, true, false, true);
redirectTracker.Observe(32, redirectFinal, redirectOrigin, true, true, true, true);
var sameOriginOffer = redirectTracker.Complete(32, false, true);
Verify(sameOriginOffer is not null && redirectTracker.IsCurrent(sameOriginOffer, redirectSource, redirectOrigin),
    "same-origin hop retains binding, while different origin still requires explicit offer");
redirectTracker.Reset();
Verify(sameOriginOffer is not null && !redirectTracker.IsCurrent(sameOriginOffer, redirectSource, redirectOrigin),
    "hidden or abandoned tab invalidates even a completed queued redirect offer");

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
var externalGeminiLaunch = NexusGeminiSystemBrowser.CreateLaunch(false);
Verify(externalGeminiLaunch is not null &&
    externalGeminiLaunch.FileName == "https://gemini.google.com/" &&
    externalGeminiLaunch.UseShellExecute &&
    externalGeminiLaunch.Arguments.Length == 0 &&
    externalGeminiLaunch.ArgumentList.Count == 0 &&
    externalGeminiLaunch.Verb.Length == 0 &&
    externalGeminiLaunch.WorkingDirectory.Length == 0,
    "Nexus manual provisional Gemini opens only official fixed root in system browser, no args or elevation");
Verify(NexusGeminiSystemBrowser.CreateLaunch(true) is null,
    "Nexus manual Gemini launch refuses elevated process");


// Android NexusGroup parity fixtures, with a stricter native public-link guard.
var nexus = new NexusGroup();
int[] liveTabs = [1,2,3,4,5];

// Windows custom names and ChatGPT/Dudù distinction match the Android model.
var namedNexus = new NexusGroup();
Verify(namedNexus.Select([1,3],liveTabs), "Nexus named fixture tabs");
Verify(namedNexus.SetLabel(1,NexusGroup.Alias.ChatGPT,liveTabs) &&
    namedNexus.SetLabel(3,NexusGroup.Alias.Dudu,liveTabs) &&
    namedNexus.Label(1)!=namedNexus.Label(3), "Nexus ChatGPT and Dudu are separate local presets");
Verify(namedNexus.SetCustomLabel(3,"  Revisore locale  ",liveTabs) &&
    namedNexus.CustomLabel(3)=="Revisore locale" && namedNexus.Label(3)==NexusGroup.Alias.None,
    "Nexus custom name replaces preset and trims");
Verify(!namedNexus.SetCustomLabel(2,"Outside",liveTabs), "Nexus custom name only for member");
foreach(var invalid in new[] {" ",new string('x',33),"https://some.host","me@example.test",
    "line\nfeed","format\u202Ename","tag\U000E0001name","ghp_abcdefghijklmnopqrstuvwxyz","password=secret"})
    Verify(!namedNexus.SetCustomLabel(3,invalid,liveTabs) && namedNexus.CustomLabel(3)=="Revisore locale",
        "Nexus rejects unsafe custom name without rewriting last name");
var namedMessage=namedNexus.Add(NexusGroup.Role.External,3,NexusGroup.Kind.Text,"Manual answer",liveTabs);
Verify(namedMessage is {Label:NexusGroup.Alias.None,CustomLabel:"Revisore locale"},
    "Nexus external custom origin snapshot");
var namedPreview=namedNexus.Forward(namedMessage!.Id,1,liveTabs);
Verify(namedPreview is {Recipient:1,Payload:"Manual answer"} && namedNexus.StillCurrent(namedPreview,liveTabs),
    "Nexus exact named recipient preview");

Verify(namedNexus.ReplaceIntents(3,"owner/repo",[NexusGroup.Scope.AuditRead],liveTabs),
    "Nexus label validation fixture local intent");
foreach (var unsafeLabel in new[] {"\u00a0","\u3000","\u202f"," \u00a0\u3000 ",
    "\u2028","\u2029","Revisore\u2028Gemini","Revisore\u2029Gemini",
    "\nRevisore locale","Revisore locale\r","\u0000Revisore locale","Revisore\u200f locale"}) {
    Verify(!namedNexus.SetCustomLabel(3,unsafeLabel,liveTabs) &&
        namedNexus.CustomLabel(3)=="Revisore locale" &&
        namedNexus.StillCurrent(namedPreview,liveTabs) &&
        namedNexus.Messages.Single().CustomLabel=="Revisore locale" &&
        namedNexus.HasIntent(3,"owner/repo",NexusGroup.Scope.AuditRead,liveTabs) &&
        !namedNexus.HasIntent(3,"owner/repo",NexusGroup.Scope.Merge,liveTabs),
        "Nexus invalid invisible/split label leaves name, preview, history and local scopes intact");
}
string nexusUnicodeLabel="Revisore\u00a0日本語 \U0001F9EA";
Verify(namedNexus.SetCustomLabel(3,"  "+nexusUnicodeLabel+"  ",liveTabs) &&
    namedNexus.CustomLabel(3)==nexusUnicodeLabel &&
    !namedNexus.StillCurrent(namedPreview,liveTabs) &&
    namedNexus.Messages.Single().CustomLabel=="Revisore locale",
    "Nexus valid Unicode name preserved, valid rename revokes preview only");
Verify(namedNexus.SetCustomLabel(3,"Revisore locale",liveTabs),"Nexus restore named fixture");
namedPreview=namedNexus.Forward(namedMessage!.Id,1,liveTabs);
Verify(namedNexus.StillCurrent(namedPreview,liveTabs),"Nexus new preview after valid rename");
Verify(namedNexus.SetCustomLabel(1,"Chat locale",liveTabs) && !namedNexus.StillCurrent(namedPreview,liveTabs),
    "Nexus destination rename invalidates prepared preview");
Verify(namedNexus.SetLabel(3,NexusGroup.Alias.Gemini,liveTabs) &&
    namedNexus.CustomLabel(3)=="" && namedNexus.Messages.Single().CustomLabel=="Revisore locale",
    "Nexus preset clears current custom name, historical source unchanged");
Verify(namedNexus.SetCustomLabel(3,"Analisi",liveTabs), "Nexus custom name reassigned");
var closingPreview=namedNexus.Forward(namedMessage.Id,3,liveTabs);
namedNexus.Forget(3);
Verify(namedNexus.CustomLabel(3)=="" && !namedNexus.StillCurrent(closingPreview,liveTabs) &&
    namedNexus.Messages.Single().CustomLabel=="Revisore locale", "Nexus unlink clears current name, invalidates preview, preserves history");
Verify(namedNexus.Select([1,5],liveTabs) && namedNexus.CustomLabel(5)=="" &&
    namedNexus.Label(5)==NexusGroup.Alias.None, "Nexus new serial receives no old name");
namedNexus.Clear();
Verify(namedNexus.CustomLabel(1)=="" && namedNexus.Messages.Count==0,"Nexus clear removes names and history");

Verify(nexus.Participants(liveTabs).Count == 0, "Nexus empty by default");
Verify(!nexus.Select([1,2,3,4,5],liveTabs), "Nexus max four tabs");
Verify(!nexus.Select([0],liveTabs) && !nexus.Select([8],liveTabs),"Nexus only opaque live serials");
Verify(nexus.Select([1,3],liveTabs) && nexus.Participants(liveTabs).SequenceEqual([1,3]),"Nexus select explicit tabs");
Verify(nexus.SetLabel(1,NexusGroup.Alias.Dudu,liveTabs) && !nexus.SetLabel(2,NexusGroup.Alias.Gemini,liveTabs),"Nexus labels only selected tabs");
var nexusOwner=nexus.Add(NexusGroup.Role.Owner,0,NexusGroup.Kind.Text,"Hello\nworld",liveTabs);
var nexusExternal=nexus.Add(NexusGroup.Role.External,1,NexusGroup.Kind.Text,"External answer",liveTabs);
var nexusEvidence=nexus.Add(NexusGroup.Role.Evidence,3,NexusGroup.Kind.PublicLink,"https://youtu.be/AbC123?tracking=foo#fragment",liveTabs);
Verify(nexusOwner is { Source:0,Role:NexusGroup.Role.Owner,Payload:"Hello\nworld" },"Nexus manual owner message");
Verify(nexusExternal is { Label:NexusGroup.Alias.Dudu,Role:NexusGroup.Role.External },"Nexus unverified external alias snapshot");
Verify(nexusEvidence?.Payload=="https://youtu.be/AbC123","Nexus strip query and fragment");
Verify(nexus.Add(NexusGroup.Role.External,2,NexusGroup.Kind.Text,"not selected",liveTabs)==null,"Nexus reject absent source");
Verify(nexus.Add(NexusGroup.Role.Owner,1,NexusGroup.Kind.Text,"forged owner",liveTabs)==null,"Nexus owner cannot be forged");
foreach(var invalid in new[]{ " ",new string('a',2001),"token=abc","ghp_abc123456789012345","a\0b","password=secret" })
    Verify(nexus.Add(NexusGroup.Role.Owner,0,NexusGroup.Kind.Text,invalid,liveTabs)==null,"Nexus reject invalid or credential-like text");
foreach(var invalid in new[]{"file:///tmp/private","http://www.youtube.com/","https://user:token@www.youtube.com/",
    "https://localhost/","https://10.0.0.1/","https://accounts.google.com/login","https://aivexus.pages.dev/",
    "https://preview.aivexus.pages.dev/","https://aivexus-pages.cloudflareaccess.com/","https://github.com/login",
    "https://www.youtube.com/%2fauth","https://www.youtube.com/../watch","https://www.youtube.com:444/watch"})
    Verify(nexus.Add(NexusGroup.Role.Owner,0,NexusGroup.Kind.PublicLink,invalid,liveTabs)==null,"Nexus reject unsafe public locator");
var forward=nexus.Forward(nexusExternal!.Id,3,liveTabs);
Verify(forward?.Payload==nexusExternal.Payload && nexus.StillCurrent(forward,liveTabs),"Nexus explicit recipient and exact preview");
Verify(nexus.Forward(nexusExternal.Id,2,liveTabs)==null,"Nexus cannot forward outside group");
Verify(nexus.SetLabel(1,NexusGroup.Alias.Grok,liveTabs) && !nexus.StillCurrent(forward,liveTabs) &&
    nexus.Messages[1].Label==NexusGroup.Alias.Dudu,"Nexus alias change invalidates preview, snapshot preserved");
Verify(!nexus.HasIntent(1,"owner/repo",NexusGroup.Scope.AuditRead,liveTabs),"Nexus local intents default deny");
Verify(nexus.ReplaceIntents(1,"owner/repo",[NexusGroup.Scope.AuditRead],liveTabs),"Nexus local intention recorded");
Verify(nexus.HasIntent(1,"OWNER/REPO",NexusGroup.Scope.AuditRead,liveTabs) &&
    !nexus.HasIntent(1,"owner/repo",NexusGroup.Scope.Merge,liveTabs) &&
    !nexus.HasIntent(3,"owner/repo",NexusGroup.Scope.AuditRead,liveTabs),"Nexus exact repo and independent scope");
Verify(!nexus.ReplaceIntents(1,"owner/../bad",[NexusGroup.Scope.Merge],liveTabs),"Nexus reject traversal repo");
Verify(nexus.ReplaceIntents(1,"owner/repo",[NexusGroup.Scope.Propose,NexusGroup.Scope.BranchPr],liveTabs) &&
    !nexus.HasIntent(1,"owner/repo",NexusGroup.Scope.AuditRead,liveTabs),"Nexus replace independent flags");
nexus.RevokeIntents(1,"owner/repo",liveTabs);
Verify(!nexus.HasIntent(1,"owner/repo",NexusGroup.Scope.Propose,liveTabs),"Nexus revoke local flags");
for (var index=0;index<8;index++) Verify(nexus.ReplaceIntents(1,"owner/repo"+index,Enum.GetValues<NexusGroup.Scope>(),liveTabs),"Nexus bounded local flags");
Verify(!nexus.ReplaceIntents(1,"owner/extra",[NexusGroup.Scope.Merge],liveTabs),"Nexus maximum 32 flags");
var oldPreview=nexus.Forward(nexusOwner!.Id,1,liveTabs);
nexus.Forget(1);
Verify(!nexus.StillCurrent(oldPreview,liveTabs) && !nexus.HasIntent(1,"owner/repo0",NexusGroup.Scope.Merge,liveTabs),"Nexus close revokes preview and flags");
Verify(nexus.Select([3,5],liveTabs) && nexus.Label(5)==NexusGroup.Alias.None,"Nexus new serial receives no old alias");
for (var index=nexus.Messages.Count;index<20;index++)
    Verify(nexus.Add(NexusGroup.Role.Owner,0,NexusGroup.Kind.Text,"manual",liveTabs)!=null,"Nexus bounded timeline");
Verify(nexus.Add(NexusGroup.Role.Owner,0,NexusGroup.Kind.Text,"overflow",liveTabs)==null,"Nexus no silent eviction");
nexus.ClearMessages();
Verify(nexus.Messages.Count==0 && nexus.Forward(nexusOwner.Id,3,liveTabs)==null,"Nexus clear timeline");
nexus.Clear();
Verify(nexus.Participants(liveTabs).Count==0 && nexus.Messages.Count==0,"Nexus clear group without persistence");

// Same manual audit fixture and independently computed hash as Android.
static void TestNexusManualAudit()
{
    var group = new NexusGroup();
    int[] live = [1,2,3];
    const string repo = "Owner/Repo", commit = "0123456789ABCDEF0123456789ABCDEF01234567";
    const string brief = "Audit à deux\nsource: 🧪";
    Verify(group.Select(live,live), "Audit selected live tabs");
    Verify(group.SetCustomLabel(1,"Reviewer",live), "Audit label A");
    Verify(group.SetCustomLabel(2,"Reviewer",live), "Audit same label B, distinct serial");
    Verify(group.StartAudit(repo,commit,brief,1,2,live) is null, "Audit default deny");
    Verify(group.ReplaceIntents(1,repo,[NexusGroup.Scope.AuditRead],live), "Audit A read intention");
    Verify(group.ReplaceIntents(2,repo,[NexusGroup.Scope.Propose],live), "Audit B propose not read");
    Verify(group.StartAudit(repo,commit,brief,1,2,live) is null, "Audit both need read");
    Verify(group.ReplaceIntents(2,repo,[NexusGroup.Scope.Propose,NexusGroup.Scope.AuditRead],live), "Audit B read intention");
    Verify(group.StartAudit(repo,commit,brief,1,1,live) is null, "Audit distinct serials");
    Verify(group.StartAudit(repo,commit,brief,1,3,live) is null, "Audit reject nonauthorized member");
    Verify(group.StartAudit("Owner/Other",commit,brief,1,2,live) is null, "Audit exact repo");
    Verify(group.StartAudit(repo,"main",brief,1,2,live) is null, "Audit exact commit");
    Verify(group.StartAudit(repo,commit+"\n",brief,1,2,live) is null,"Audit reject commit newline");
    Verify(group.StartAudit(repo,commit,new string('x',2001),1,2,live) is null, "Audit brief bound");
    Verify(group.StartAudit(repo,commit,"token=abc",1,2,live) is null, "Audit obvious secret defence");
    Verify(group.StartAudit(repo,commit," \u00a0",1,2,live) is null, "Audit reject blank");
    Verify(group.StartAudit(repo,commit,new string((char)0xd800,1),1,2,live) is null, "Audit reject malformed UTF16");
    var packet = group.StartAudit(repo,commit,brief,1,2,live);
    Verify(packet is { Repository: "owner/repo" }, "Audit repo canonical");
    Verify(packet!.Commit==commit.ToLowerInvariant(), "Audit commit canonical");
    Verify(packet.Brief==brief, "Audit preserve exact approved text");
    Verify(packet.Sha256=="fc080ff4acaa7b892fdede12e075d6ce21fe34ac57b99212c429293a40289160", "Audit shared canonical UTF8 hash");
    long id=packet.Id; string hash=packet.Sha256;
    var status0=group.GetAuditStatus(live);
    Verify(status0 is not null && status0.Brief==packet && status0.A.Serial==1 && status0.B.Serial==2 &&
        !status0.PreparedA && !status0.PreparedB && !status0.CopiedA && !status0.CopiedB && !status0.ImportedA && !status0.ImportedB,
        "Audit resume snapshot contains exact packet and no implicit captures");
    Verify(group.PrepareAuditBrief(id,hash,3,live) is null, "Audit reject third recipient");
    Verify(group.PrepareAuditBrief(id,"bad",1,live) is null, "Audit reject wrong digest");
    Verify(!group.AuditBriefCurrent(id,hash,1,live), "Audit no implicit capture");
    Verify(!group.ImportAuditReview(id,hash,1,"Early",live), "Audit no import before explicit capture");
    Verify(!group.RecordAuditCopy(id,hash,1,live), "Audit no receipt without explicit prepare");
    var a=group.PrepareAuditBrief(id,hash,1,live);
    var b=group.PrepareAuditBrief(id,hash,2,live);
    Verify(a is not null && a==b && a==packet, "Audit identical immutable packet");
    Verify(group.AuditBriefCurrent(id,hash,1,live), "Audit A capture current");
    Verify(group.AuditBriefCurrent(id,hash,2,live), "Audit B capture current");
    Verify(!group.AuditBriefCurrent(id,hash,3,live), "Audit no third capture");
    Verify(!group.RecordAuditCopy(id,hash,3,live), "Audit no third copy receipt");
    Verify(!group.RecordAuditCopy(id,"wrong",1,live), "Audit reject wrong digest receipt");
    Verify(!group.ImportAuditReview(id,hash,1,"Clipboard failed",live), "Audit prepare alone is not copy receipt");
    Verify(group.GetAuditStatus(live) is { PreparedA: true, CopiedA: false, PreparedB: true, CopiedB: false },
        "Audit failure or cancellation remains un-copied");
    Verify(group.RecordAuditCopy(id,hash,1,live), "Audit explicit A clipboard success");
    Verify(group.RecordAuditCopy(id,hash,2,live), "Audit explicit B clipboard success");
    Verify(!group.ImportAuditReview(id,"wrong",1,"Bad hash",live), "Audit reject review wrong hash");
    Verify(!group.ImportAuditReview(id,hash,3,"Not a reviewer",live), "Audit reject other response");
    Verify(!group.ImportAuditReview(id,hash,1,"password=secret",live), "Audit reject secret response");
    Verify(!group.ImportAuditReview(id,hash,1,new string('x',2001),live), "Audit reject oversized response");
    Verify(group.ImportAuditReview(id,hash,2,"B disagrees",live), "Audit B first independent answer");
    Verify(group.GetAuditPair(id,hash,live) is null, "Audit hide one answer");
    Verify(group.GetAuditStatus(live) is { PreparedA: true, PreparedB: true, CopiedA: true, CopiedB: true, ImportedA: false, ImportedB: true },
        "Audit resume snapshot knows completion flags, not one answer");
    Verify(group.ReconcileAudit(id,hash,"agree","dissent",live) is null, "Audit no early reconciliation");
    Verify(!group.ImportAuditReview(id,hash,2,"Overwrite B",live), "Audit reject duplicate B");
    Verify(group.ImportAuditReview(id,hash,1,"A agrees",live), "Audit A second independent answer");
    var pair=group.GetAuditPair(id,hash,live);
    Verify(pair is not null && pair.ReviewerA.Member.Serial==1 && pair.ReviewerB.Member.Serial==2, "Audit source ID not arrival order");
    Verify(pair!.ReviewerA.Member.CustomLabel==pair.ReviewerB.Member.CustomLabel, "Audit duplicate labels don't alias");
    Verify(pair.ReviewerA.OwnerImportedText=="A agrees", "Audit A provenance owner assertion");
    Verify(pair.ReviewerB.OwnerImportedText=="B disagrees", "Audit B provenance owner assertion");
    Verify(group.ReconcileAudit(id,hash,"same evidence","opposite findings",live)?.Pair==pair, "Audit owner agreement and dissent");
    Verify(group.ReconcileAudit(id,hash,"same evidence","token=abc",live) is null, "Audit reject secret reconciliation");
    Verify(group.Messages.Count==0, "Audit no leak to ordinary chat");
    Verify(!group.HasIntent(1,repo,NexusGroup.Scope.Propose,live), "Audit no propose grant");
    Verify(!group.HasIntent(1,repo,NexusGroup.Scope.BranchPr,live), "Audit no PR grant");
    Verify(!group.HasIntent(1,repo,NexusGroup.Scope.Merge,live), "Audit no merge grant");
    group.RevokeIntents(2,repo,live);
    Verify(!group.AuditBriefCurrent(id,hash,1,live), "Audit revoke invalidates capture");
    Verify(group.GetAuditPair(id,hash,live) is null, "Audit revoke clears results");
    Verify(group.GetAuditStatus(live) is null, "Audit revoke clears resume snapshot");
    Verify(!group.RecordAuditCopy(id,hash,1,live), "Audit revoke rejects late receipt");
    Verify(group.ReplaceIntents(2,repo,[NexusGroup.Scope.AuditRead],live), "Audit reauthorize B");
    Verify(group.GetAuditPair(id,hash,live) is null, "Audit regrant does not resurrect");
    var restart=group.StartAudit(repo,commit,brief,1,2,live);
    Verify(restart is not null && restart.Id!=id && restart.Sha256==hash, "Audit fresh ID identical digest");
    Verify(!group.ImportAuditReview(id,hash,1,"Late previous reply",live), "Audit reject stale previous ID");
    Verify(!group.RecordAuditCopy(id,hash,1,live), "Audit reject stale previous receipt");
    Verify(group.PrepareAuditBrief(restart!.Id,hash,1,live) is not null, "Audit prepare fresh");
    Verify(group.SetCustomLabel(1,"New name",live), "Audit rename");
    Verify(!group.AuditBriefCurrent(restart.Id,hash,1,live), "Audit rename revokes");
    Verify(!group.RecordAuditCopy(restart.Id,hash,1,live), "Audit rename rejects receipt");
    Verify(!group.ImportAuditReview(restart.Id,hash,1,"Late reply",live), "Audit old member label stale");
    var renamed=group.StartAudit(repo,commit,brief,1,2,live)!;
    group.ClearMessages();
    Verify(group.PrepareAuditBrief(renamed.Id,hash,1,live) is null, "Audit clear chat revokes");
    var cleared=group.StartAudit(repo,commit,brief,1,2,live)!;
    Verify(group.PrepareAuditBrief(cleared.Id,hash,1,live) is not null, "Audit capture new");
    Verify(!group.AuditBriefCurrent(cleared.Id,hash,1,[1,3]), "Audit closed other reviewer revokes");
    Verify(group.Select(live,live), "Audit rejoin explicit");
    Verify(group.ReplaceIntents(2,repo,[NexusGroup.Scope.AuditRead],live), "Audit rejoin grant fresh");
    var rejoined=group.StartAudit(repo,commit,brief,1,2,live)!;
    Verify(group.PrepareAuditBrief(rejoined.Id,hash,1,live) is not null, "Audit rejoin prepare");
    Verify(group.ReplaceIntents(2,repo,[NexusGroup.Scope.Propose],live), "Audit replace flags");
    Verify(!group.AuditBriefCurrent(rejoined.Id,hash,1,live), "Audit replace read revokes");
    Verify(group.ReplaceIntents(2,repo,[NexusGroup.Scope.AuditRead],live), "Audit restore read");
    var cancelled=group.StartAudit(repo,commit,brief,1,2,live)!;
    group.CancelAudit();
    Verify(group.PrepareAuditBrief(cancelled.Id,hash,1,live) is null, "Audit explicit cancel");
    var finalPacket=group.StartAudit(repo,commit,brief+"!",1,2,live)!;
    Verify(finalPacket.Sha256!=hash, "Audit changed brief changed digest");
    group.Clear();
    Verify(group.PrepareAuditBrief(finalPacket.Id,finalPacket.Sha256,1,live) is null, "Audit group clear revokes");
}
TestNexusManualAudit();

// Gemini authentication is a provider limitation, not an origin exception.
const string geminiOriginFixture = "https://gemini.google.com";
const string googleLoginFixture = "https://accounts.google.com/v3/signin/identifier?flow=synthetic-fixture";
var googleLoginDenial = BrowserAddress.NavigationDenial(googleLoginFixture,geminiOriginFixture,true);
Verify(googleLoginDenial is not null && googleLoginDenial.Contains("browser di sistema") &&
    googleLoginDenial.Contains("sessione resta separata") && !googleLoginDenial.Contains("synthetic-fixture"),
    "Gemini blocked Google redirect gives safe diagnostic without query");
Verify(BrowserAddress.NavigationDenial(googleLoginFixture,geminiOriginFixture,false)==googleLoginDenial,
    "Gemini direct account navigation still denied");
Verify(BrowserAddress.NavigationDenial("https://accounts.google.com.evil.invalid/signin",geminiOriginFixture,true)
    !=googleLoginDenial, "Gemini diagnostic exact account origin only");
Verify(BrowserAddress.NavigationDenial("https://accounts.google.com:444/signin",geminiOriginFixture,true)
    !=googleLoginDenial, "Gemini diagnostic never relaxes strict HTTPS port");
Verify(BrowserAddress.NavigationDenial(googleLoginFixture,"https://other.invalid",true)!=googleLoginDenial,
    "Gemini diagnostic exact approved source only");
Verify(BrowserAddress.NavigationDenial("https://gemini.google.com/app",geminiOriginFixture,false) is null,
    "Gemini same origin unchanged");
Verify(BrowserAddress.NavigationDenial("https://example.net/read",geminiOriginFixture,true) ==
    "Reindirizzamento esterno bloccato. Apri direttamente l'indirizzo HTTPS finale.",
    "Gemini unrelated cross-origin redirect remains blocked");
Verify(BrowserAddress.DirectLinkProposal("https://gemini.google.com/app",googleLoginFixture,geminiOriginFixture,true,false,true) is null &&
    BrowserAddress.RedirectProposal("https://gemini.google.com/app",googleLoginFixture,geminiOriginFixture) is null,
    "Gemini no direct or redirect proposal for authentication query");
Verify(BrowserAddress.DirectLinkProposal("https://gemini.google.com/app","https://accounts.google.com/signin",geminiOriginFixture,true,false,true) is null &&
    BrowserAddress.RedirectProposal("https://gemini.google.com/app","https://accounts.google.com/signin",geminiOriginFixture) is null,
    "Gemini no proposal for authentication even without query");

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
// Real observed public search shape: DDG appends a single web-mode
// parameter. The destination remains canceled until explicit native approval.
const string ddgWebSearch = "https://duckduckgo.com/?q=gemini&ia=web";
const string geminiLocaleRoot = "https://gemini.google.com/?hl=it";
Verify(BrowserAddress.DirectLinkProposal(ddgWebSearch, proposalTarget, proposalOrigin, true, false, true) == proposalTarget &&
    BrowserAddress.DirectLinkProposal(ddgWebSearch, geminiLocaleRoot, proposalOrigin, true, false, true) == geminiLocaleRoot &&
    BrowserAddress.DirectLinkProposal(proposalSource, geminiLocaleRoot, proposalOrigin, true, false, true) == geminiLocaleRoot,
    "DDG web-mode source and bounded Gemini locale destination preserve exact proposal");
Verify(BrowserAddress.ConfirmedDirectPage("https://gemini.google.com/?hl=en-US") == "https://gemini.google.com/?hl=en-US" &&
    SavedSites.Page(geminiLocaleRoot) is null && BrowserAddress.PublicRedirectPage(geminiLocaleRoot) is null &&
    BrowserAddress.RedirectProposal(proposalTarget, geminiLocaleRoot, "https://example.net") is null &&
    BrowserAddress.NavigationDenial(geminiLocaleRoot, proposalOrigin, false) is not null,
    "locale root is not a bookmark, redirect permit, or existing navigation grant");
Verify(BrowserAddress.PopupLinkProposal(ddgWebSearch, geminiLocaleRoot, proposalOrigin, true, ddgWebSearch,12,12) == geminiLocaleRoot &&
    BrowserAddress.PopupLinkProposal(ddgWebSearch, geminiLocaleRoot, proposalOrigin, true, proposalSource,12,12) is null &&
    BrowserAddress.PopupLinkProposal(ddgWebSearch, geminiLocaleRoot, proposalOrigin, true, ddgWebSearch,12,13) is null &&
    BrowserAddress.DirectLinkProposal(ddgWebSearch, geminiLocaleRoot, proposalOrigin, false, false, true) is null &&
    BrowserAddress.DirectLinkProposal(ddgWebSearch, geminiLocaleRoot, proposalOrigin, true, true, true) is null &&
    BrowserAddress.DirectLinkProposal(ddgWebSearch, geminiLocaleRoot, proposalOrigin, true, false, false) is null &&
    BrowserAddress.DirectLinkProposal(ddgWebSearch, geminiLocaleRoot, "https://example.org", true, false, true) is null,
    "Gemini locale exception does not bypass gesture, frame, new-document or origin guards");
foreach (var badSearch in new[]{
    "https://duckduckgo.com/?q=gemini&ia=web&token=x",
    "https://duckduckgo.com/?q=gemini&q=other&ia=web",
    "https://duckduckgo.com/?q=gemini&ia=web&ia=web",
    "https://duckduckgo.com/?q=gemini&ia=images",
    "https://duckduckgo.com/?ia=web&q=gemini",
    "https://duckduckgo.com/?q=gemini%26ia%3Dweb",
    "https://duckduckgo.com/?q=https%3A%2F%2Fexample.org&ia=web",
    "https://duckduckgo.com/signin?q=gemini&ia=web",
    "https://duckduckgo.com.evil.example.net/?q=gemini&ia=web",
    "https://example.net/?q=gemini&ia=web"})
    Verify(BrowserAddress.DirectLinkProposal(badSearch,geminiLocaleRoot,
        new Uri(badSearch).GetLeftPart(UriPartial.Authority), true,false,true) is null,
        "DDG search-mode exception rejects other query, origin, mode, encoding and path");
foreach (var badDestination in new[]{
    "https://gemini.google.com/?hl=it&hl=en",
    "https://gemini.google.com/?hl=it&token=x",
    "https://gemini.google.com/?hl=it&continue=https%3A%2F%2Fexample.net",
    "https://gemini.google.com/?hl=it&",
    "https://gemini.google.com/?hl=%69t",
    "https://gemini.google.com/?hl=it#fragment",
    "https://gemini.google.com/?hl=italian",
    "https://gemini.google.com/?hl=IT",
    "https://gemini.google.com:443/?hl=it",
    "https://name@gemini.google.com/?hl=it",
    "https://gemini.google.com/out?hl=it",
    "https://gemini.google.com/login?hl=it",
    "https://gemini.google.com.evil.example.net/?hl=it",
    "https://example.net/?hl=it",
    "https://accounts.google.com/?hl=it",
    "https://accounts.google.com/signin"})
    Verify(BrowserAddress.DirectLinkProposal(ddgWebSearch,badDestination,proposalOrigin,true,false,true) is null,
        "locale exception refuses nonroot/non-Gemini, mixed query, credential, noncanonical and login destinations");
Verify(BrowserAddress.NavigationDenial("https://accounts.google.com/signin",geminiOriginFixture,true)==googleLoginDenial,
    "Google embedded sign-in still blocked; the system-browser diagnostic stays unchanged");

const string publicVideo = "https://www.youtube.com/watch?v=QwErTyUiOp1";
Verify(BrowserAddress.DirectLinkProposal(proposalSource, publicVideo, proposalOrigin, true, false, true) == publicVideo,
    "only the exact public YouTube watch ID can be proposed");
Verify(BrowserAddress.PopupLinkProposal(proposalSource,publicVideo,proposalOrigin,true,proposalSource,12,12)==publicVideo,
    "new-window request from exact main frame and explicit gesture preserves existing public link policy");
Verify(BrowserAddress.PopupLinkProposal(proposalSource,publicVideo,proposalOrigin,false,proposalSource,12,12) is null &&
    BrowserAddress.PopupLinkProposal(proposalSource,publicVideo,proposalOrigin,true,proposalSource,12,13) is null &&
    BrowserAddress.PopupLinkProposal(proposalSource,publicVideo,proposalOrigin,true,proposalSource,0,0) is null &&
    BrowserAddress.PopupLinkProposal(proposalSource,publicVideo,proposalOrigin,true,"https://example.net/frame",12,12) is null &&
    BrowserAddress.PopupLinkProposal(proposalSource,publicVideo,proposalOrigin,true,null,12,12) is null,
    "reject popup without user gesture, main frame identity, or exact document");
foreach (var blockedPopup in new[]{"https://www.youtube.com/watch?v=QwErTyUiOp1&token=sample",
    "https://example.org/redirect", "http://example.org/public", "file:///tmp/private"}) {
    Verify(BrowserAddress.PopupLinkProposal(proposalSource,blockedPopup,proposalOrigin,true,proposalSource,12,12) is null,
        "new window offers cannot bypass direct target policy");
}

Verify(BrowserAddress.ConfirmedDirectPage(publicVideo) == publicVideo &&
    SavedSites.Page(publicVideo) is null,
    "confirmed watch destinations never become saved/reopenable query locators");
foreach (var blockedVideo in new[] {
    "https://www.youtube.com/watch?v=short", "https://www.youtube.com/watch?v=QwErTyUiOp1&token=sample",
    "https://www.youtube.com/watch?v=QwErTyUiOp1&list=sample", "https://www.youtube.com/watch?v=QwErTyUiOp1#t=10",
    "https://www.youtube.com/watch?x=sample&v=QwErTyUiOp1", "https://www.youtube.com/watch?v=QwErTyUiOp%31",
    "https://www.youtube.com.evil.example.net/watch?v=QwErTyUiOp1", "https://youtube.com:443/watch?v=QwErTyUiOp1",
    "https://name@www.youtube.com/watch?v=QwErTyUiOp1", "https://www.youtube.com/redirect?v=QwErTyUiOp1" })
    Verify(BrowserAddress.DirectLinkProposal(proposalSource, blockedVideo, proposalOrigin, true, false, true) is null,
        "do not propose arbitrary YouTube or lookalike query/redirect destinations");


// One public immutable file, never automatic repository access or dispatch.
{
    var lease=new NexusGitHubFile.ReadFlight<string>();
    var unfinished=new TaskCompletionSource<string>();int starts=0;
    var raw=lease.TryBegin(()=>{starts++;return unfinished.Task;});
    Verify(raw==unfinished.Task && lease.TryBegin(()=>{starts++;return Task.FromResult("forbidden");}) is null && starts==1,
        "Nexus file raw read lease survives caller timeout or abandonment");
    unfinished.SetResult("settled");
    Verify(lease.TryBegin(()=>{starts++;return Task.FromResult("next");}) is {IsCompletedSuccessfully:true} && starts==2,
        "Nexus file releases read lease only after true settle");
    var reentrant=new NexusGitHubFile.ReadFlight<string>();
    int nestedStarts=0;
    var originalTask=Task.FromResult("settled");
    Verify(ReferenceEquals(reentrant.TryBegin(()=>{
        Verify(reentrant.IsBusy&&reentrant.TryBegin(()=>{nestedStarts++;return originalTask;}) is null,
            "Nexus flight reserved before reentrant native callback");
        return originalTask;
    }),originalTask)&&nestedStarts==0&&!reentrant.IsBusy,
        "Nexus preserves exact task identity and releases successful synchronous start");

    var concurrent=new NexusGitHubFile.ReadFlight<string>();
    using(var entered=new ManualResetEventSlim())
    using(var proceed=new ManualResetEventSlim()) {
        var native=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var starter=Task.Factory.StartNew(()=>concurrent.TryBegin(()=>{
            entered.Set();
            if(!proceed.Wait(TimeSpan.FromSeconds(5)))throw new TimeoutException();
            return native.Task;
        }));
        try {
            Verify(entered.Wait(TimeSpan.FromSeconds(5))&&concurrent.IsBusy&&
                concurrent.TryBegin(()=>{nestedStarts++;return originalTask;}) is null,
                "Nexus concurrent reservation cannot overwrite native task before assignment");
        } finally {proceed.Set();}
        Verify(ReferenceEquals(starter.GetAwaiter().GetResult(),native.Task)&&concurrent.IsBusy&&nestedStarts==0,
            "Nexus concurrent winner owns actual task after assignment");
        native.SetResult("settled");
        Verify(!concurrent.IsBusy&&!concurrent.IsUncertain,"Nexus successful native task settles concurrency lease");
    }
    var thrown=new NexusGitHubFile.ReadFlight<string>();
    var startFailure=new InvalidOperationException("synthetic start failure");
    bool sameException=false;
    try {thrown.TryBegin(()=>throw startFailure);}
    catch(InvalidOperationException ex) {sameException=ReferenceEquals(ex,startFailure);}
    Verify(sameException&&thrown.IsUncertain&&thrown.IsBusy&&thrown.TryBegin(()=>originalTask) is null,
        "Nexus unknown synchronous native start propagates exception and blocks future reads");
    var faulted=new NexusGitHubFile.ReadFlight<string>();
    var pendingFault=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
    var rawFault=faulted.TryBegin(()=>pendingFault.Task);
    Verify(ReferenceEquals(rawFault,pendingFault.Task)&&faulted.IsBusy&&!faulted.IsUncertain,
        "Nexus pending asynchronous native task is owned before a fault");
    var asynchronousFailure=new IOException("synthetic failure");
    pendingFault.SetException(asynchronousFailure);
    bool sameFault=false;
    try {rawFault!.GetAwaiter().GetResult();}
    catch(IOException ex) {sameFault=ReferenceEquals(ex,asynchronousFailure);}
    Verify(sameFault&&faulted.IsBusy&&faulted.IsUncertain&&faulted.TryBegin(()=>originalTask) is null,
        "Nexus faulted native task never exposes availability or loses original exception");
    var canceledFlight=new NexusGitHubFile.ReadFlight<string>();
    var pendingCancel=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
    var rawCancel=canceledFlight.TryBegin(()=>pendingCancel.Task);
    Verify(ReferenceEquals(rawCancel,pendingCancel.Task)&&canceledFlight.IsBusy&&!canceledFlight.IsUncertain,
        "Nexus pending asynchronous native task is owned before cancellation");
    pendingCancel.SetCanceled();
    Verify(rawCancel!.IsCanceled&&canceledFlight.IsBusy&&canceledFlight.IsUncertain&&canceledFlight.TryBegin(()=>originalTask) is null,
        "Nexus canceled native task is not proof of settlement");
    const string commit="0123456789abcdef0123456789abcdef01234567";
    var url="https://api.github.com/repos/owner/repo/contents/src/example.cs?ref="+commit;
    var request=NexusGitHubFile.ParseApi(url)!;
    Verify(request is not null && request.Repository=="owner/repo" && request.Commit==commit && request.Path=="src/example.cs", "Nexus file exact public API identity");
    foreach(var bad in new[]{url.Replace("https:","http:"),url.Replace("api.github.com","api.github.com.evil.example"),
        url.Replace("api.github.com","name@api.github.com"),url.Replace("api.github.com","api.github.com:443"),
        url+"&token=sample",url+"#source",url.Replace(commit,"main"),url.Replace("src/example.cs","../file.cs"),
        url.Replace("src/example.cs","src/%2e%2e/file.cs"),url.Replace("src/example.cs",".env"),
        url.Replace("src/example.cs","src/id_rsa"),url.Replace("src/example.cs","src//file.cs")})
        Verify(NexusGitHubFile.ParseApi(bad) is null,"Nexus file rejects noncanonical or sensitive URI");
    Verify(NexusGitHubFile.IsIsolatedProfile(NexusGitHubFile.IsolatedProfileName,true) &&
        !NexusGitHubFile.IsIsolatedProfile("Default",true) &&
        !NexusGitHubFile.IsIsolatedProfile(NexusGitHubFile.IsolatedProfileName,false),"Nexus file refuses normal and non-InPrivate profiles");
    Verify(NexusGitHubFile.CanNavigatePinned(request,url,true,false,false,true) &&
        !NexusGitHubFile.CanNavigatePinned(request,url,true,true,false,true) &&
        !NexusGitHubFile.CanNavigatePinned(request,url,true,false,true,true) &&
        !NexusGitHubFile.CanNavigatePinned(request,url,false,false,false,true) &&
        !NexusGitHubFile.CanNavigatePinned(request,url+"x",true,false,false,true),"Nexus public file only one explicit exact nonredirected navigation");
    Verify(NexusGitHubFile.CanLoadPinned(request,url,"GET",true,false) &&
        !NexusGitHubFile.CanLoadPinned(request,url,"GET",true,true) &&
        !NexusGitHubFile.CanLoadPinned(request,url,"POST",true,false) &&
        !NexusGitHubFile.CanLoadPinned(request,url,"GET",false,false) &&
        !NexusGitHubFile.CanLoadPinned(request,url+"x","GET",true,false),"Nexus public file denies reload, non-GET, subresource and other target");
    Verify(NexusGitHubFile.StartDocument(url,false,true,false)==request &&
        NexusGitHubFile.StartDocument(url,true,true,false) is null &&
        NexusGitHubFile.StartDocument(url,false,false,false) is null &&
        NexusGitHubFile.StartDocument(url,false,true,true) is null,"Nexus file only exact permitted nonredirected document start");
    Verify(NexusGitHubFile.IsCurrentDocument(request,url,url,url,true,true,true,5,5) &&
        !NexusGitHubFile.IsCurrentDocument(request,url,url,url,true,false,true,5,5) &&
        !NexusGitHubFile.IsCurrentDocument(request,url,url,url,true,true,false,5,5) &&
        !NexusGitHubFile.IsCurrentDocument(request,url,url,url,false,true,true,5,5) &&
        !NexusGitHubFile.IsCurrentDocument(request,url,url,url,true,true,true,6,5) &&
        !NexusGitHubFile.IsCurrentDocument(request,url,null,url,true,true,true,5,5) &&
        !NexusGitHubFile.IsCurrentDocument(request,url,url,"draft",true,true,true,5,5),
        "Nexus file denies offstage, HTTP failure, wrong origin, stale navigation, absent completion or typed draft");
    string Fixture(byte[] data,string? sha=null,string? refUrl=null,string? path=null,int? size=null,string type="file") {
        var hash=Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(Encoding.ASCII.GetBytes($"blob {data.Length}\0").Concat(data).ToArray())).ToLowerInvariant();
        return System.Text.Json.JsonSerializer.Serialize(new {type,path=path??request.Path,name="example.cs",size=size??data.Length,encoding="base64",
            sha=sha??hash,content=Convert.ToBase64String(data),url=refUrl??url,html_url="https://github.com/owner/repo/blob/"+commit+"/"+request.Path});
    }
    var safeBytes=Encoding.UTF8.GetBytes("class Organizer { }\n");
    var receipt=new NexusGitHubFile.ResponseReceipt<object>();
    var nav=new object();var otherNav=new object();var response=new object();
    Verify(receipt.Select(nav,out _,out _)==NexusGitHubFile.ReadStage.Stale,
        "Nexus response requires allowed request identity");
    receipt.NoteAllowed(nav);
    Verify(receipt.Select(nav,out _,out _)==NexusGitHubFile.ReadStage.ResponseUnavailable &&
        receipt.Select(otherNav,out _,out _)==NexusGitHubFile.ReadStage.Stale,
        "Nexus response cannot capture before actual receipt or from another navigation");
    Verify(receipt.BeginResponse(nav),"Nexus response accepts exact opaque navigation once");
    receipt.Record(response,20);
    Verify(receipt.Select(nav,out var selectedResponse,out var selectedLength)==NexusGitHubFile.ReadStage.Content &&
        ReferenceEquals(selectedResponse,response) && selectedLength==20,
        "Nexus response retains only bounded receipt, not body");
    Verify(!receipt.BeginResponse(nav) && receipt.Select(nav,out _,out _)==NexusGitHubFile.ReadStage.Stale,
        "Nexus duplicate matching response invalidates capture");
    var noMetadata=new NexusGitHubFile.ResponseReceipt<object>();
    noMetadata.NoteAllowed(nav);Verify(noMetadata.BeginResponse(nav),"Nexus response metadata precondition");
    noMetadata.Record(response,null);
    Verify(noMetadata.Select(nav,out _,out _)==NexusGitHubFile.ReadStage.ResponseMetadata,
        "Nexus response unknown size never selects a stream");
    var deniedRepeat=new NexusGitHubFile.ResponseReceipt<object>();
    deniedRepeat.NoteAllowed(nav);deniedRepeat.Invalidate();
    Verify(!deniedRepeat.BeginResponse(nav),"Nexus response revoked or ambiguous receipt remains denied");

    Verify(NexusGitHubFile.AdmitResponseLength("application/json","20",null,false)==20 &&
        NexusGitHubFile.AdmitResponseLength("application/json; charset=utf-8","32768","identity",false)==32768,
        "Nexus response positive bounded unencoded JSON metadata admitted");
    foreach(var rejectedLength in new string?[]{null,"0","-1","32769","20,20","20 ","+20","999999"})
        Verify(NexusGitHubFile.AdmitResponseLength("application/json",rejectedLength,null,false) is null,
            "Nexus response missing, conflicting, malformed or oversized length rejected");
    Verify(NexusGitHubFile.AdmitResponseLength("text/html","20",null,false) is null &&
        NexusGitHubFile.AdmitResponseLength("application/json","20","gzip",false) is null &&
        NexusGitHubFile.AdmitResponseLength("application/json","20","identity,identity",false) is null &&
        NexusGitHubFile.AdmitResponseLength("application/json","20",null,true) is null,
        "Nexus response non-JSON, compressed, ambiguous or chunked metadata rejected");
    var fixtureJson=Fixture(safeBytes);var fixtureBytes=Encoding.UTF8.GetBytes(fixtureJson);
    using var exactStream=new MemoryStream(fixtureBytes);
    var captured=NexusGitHubFile.ReadBoundedResponse(exactStream,fixtureBytes.Length,CancellationToken.None);
    Verify(captured.Stage==NexusGitHubFile.ReadStage.Content && captured.Json==fixtureJson &&
        NexusGitHubFile.ParseEvidence(request,captured.Json) is not null,
        "Nexus response exact bounded UTF8 stream retains same strict parser");
    using var shortStream=new MemoryStream(new byte[1]);
    using var longStream=new MemoryStream(new byte[10]);
    using var invalidUtf8Stream=new MemoryStream(new byte[]{255});
    Verify(NexusGitHubFile.ReadBoundedResponse(shortStream,2,CancellationToken.None).Stage==NexusGitHubFile.ReadStage.ResponseSize &&
        NexusGitHubFile.ReadBoundedResponse(longStream,2,CancellationToken.None).Stage==NexusGitHubFile.ReadStage.ResponseSize &&
        longStream.Position==3 &&
        NexusGitHubFile.ReadBoundedResponse(invalidUtf8Stream,1,CancellationToken.None).Stage==NexusGitHubFile.ReadStage.ResponseEncoding,
        "Nexus response short, long or malformed stream rejected with declared plus one read cap");
    using var canceledStream=new MemoryStream(fixtureBytes);
    using var canceled=new CancellationTokenSource();canceled.Cancel();
    Verify(NexusGitHubFile.ReadBoundedResponse(canceledStream,fixtureBytes.Length,canceled.Token).Stage==NexusGitHubFile.ReadStage.Timeout &&
        canceledStream.Position==0,"Nexus response canceled before any bytes");
    // Reproduce the original nonzero-offset probe failure without relying
    // on WebView2 or a live network. The adapter exposes no seek/length.
    using (var priorOffsetStream=new NexusFixtureOffsetZeroStream(fixtureBytes,fixtureBytes.Length)) {
        var oldDestination=new byte[fixtureBytes.Length+1];
        var priorRead=priorOffsetStream.Read(oldDestination,0,oldDestination.Length);
        bool originalProbeFailed=false;
        try {priorOffsetStream.Read(oldDestination,priorRead,1);}
        catch(NotImplementedException) {originalProbeFailed=true;}
        Verify(priorRead==fixtureBytes.Length && originalProbeFailed && priorOffsetStream.Reads==2,
            "Nexus legacy nonzero destination offset reproduces exact EOF probe exception");
    }
    foreach(var chunk in new[] {fixtureBytes.Length,7}) {
        var offsetOnly=new NexusFixtureOffsetZeroStream(fixtureBytes,chunk);
        var normalized=NexusGitHubFile.ReadResponseContent(()=>Task.FromResult<Stream>(offsetOnly),
            fixtureBytes.Length,()=>true,CancellationToken.None).GetAwaiter().GetResult();
        Verify(normalized.Stage==NexusGitHubFile.ReadStage.Content && normalized.Json==fixtureJson &&
            NexusGitHubFile.ParseEvidence(request,normalized.Json) is not null &&
            offsetOnly.Disposed && offsetOnly.BytesRead==fixtureBytes.Length &&
            offsetOnly.EofReads==1 && offsetOnly.NonZeroOffsets==0 && offsetOnly.LastRequested==1 &&
            offsetOnly.MaxRequested==fixtureBytes.Length+1,
            "Nexus offset-zero nonseekable stream supports exact and partial reads plus actual EOF");
    }
    var offsetShort=new NexusFixtureOffsetZeroStream(new byte[1],1);
    var shortOutcome=NexusGitHubFile.ReadResponseContent(()=>Task.FromResult<Stream>(offsetShort),
        2,()=>true,CancellationToken.None).GetAwaiter().GetResult();
    Verify(shortOutcome.Stage==NexusGitHubFile.ReadStage.ResponseSize &&
        shortOutcome.Failure==NexusGitHubFile.ReadFailureKind.ShortBody &&
        shortOutcome.Json is null && offsetShort.Disposed && offsetShort.EofReads==1 &&
        offsetShort.BytesRead==1 && offsetShort.NonZeroOffsets==0,
        "Nexus nonseekable short response still fails exact declared length");
    var offsetExcess=new NexusFixtureOffsetZeroStream(new byte[4],2);
    var excessOutcome=NexusGitHubFile.ReadResponseContent(()=>Task.FromResult<Stream>(offsetExcess),
        2,()=>true,CancellationToken.None).GetAwaiter().GetResult();
    Verify(excessOutcome.Stage==NexusGitHubFile.ReadStage.ResponseSize &&
        excessOutcome.Failure==NexusGitHubFile.ReadFailureKind.ExcessBody &&
        excessOutcome.Json is null && offsetExcess.Disposed && offsetExcess.BytesRead==3 &&
        offsetExcess.LastRequested==1 && offsetExcess.NonZeroOffsets==0,
        "Nexus nonseekable extra byte remains rejected; no read beyond cap");
    var offsetEofFault=new NexusFixtureOffsetZeroStream(fixtureBytes,fixtureBytes.Length,falseEof:true);
    var eofOutcome=NexusGitHubFile.ReadResponseContent(()=>Task.FromResult<Stream>(offsetEofFault),
        fixtureBytes.Length,()=>true,CancellationToken.None).GetAwaiter().GetResult();
    Verify(eofOutcome.Stage==NexusGitHubFile.ReadStage.ResponseEofError &&
        eofOutcome.Failure==NexusGitHubFile.ReadFailureKind.NotImplemented &&
        eofOutcome.Json is null && offsetEofFault.Disposed && offsetEofFault.BytesRead==fixtureBytes.Length &&
        offsetEofFault.EofReads==0 && offsetEofFault.Reads==2 && offsetEofFault.NonZeroOffsets==0,
        "Nexus even zero-offset NotImplemented at EOF still denies payload");
    using(var offsetCancel=new CancellationTokenSource()) {
        var offsetCancelled=new NexusFixtureOffsetZeroStream(fixtureBytes,fixtureBytes.Length,onRead:offsetCancel.Cancel);
        var cancelOutcome=NexusGitHubFile.ReadResponseContent(()=>Task.FromResult<Stream>(offsetCancelled),
            fixtureBytes.Length,()=>true,offsetCancel.Token).GetAwaiter().GetResult();
        Verify(cancelOutcome.Stage==NexusGitHubFile.ReadStage.Timeout && cancelOutcome.Json is null &&
            offsetCancelled.Disposed && offsetCancelled.Reads==1 && offsetCancelled.EofReads==0,
            "Nexus cancellation before EOF denies bytes and prevents another read");
    }
    var openFailure=NexusGitHubFile.ReadResponseContent(
        ()=>Task.FromException<Stream>(new System.Runtime.InteropServices.COMException("fixture private message",unchecked((int)0x800700e8))),
        fixtureBytes.Length,()=>true,CancellationToken.None).GetAwaiter().GetResult();
    Verify(openFailure.Stage==NexusGitHubFile.ReadStage.ResponseOpenError && openFailure.Failure==NexusGitHubFile.ReadFailureKind.NoData &&
        openFailure.Json is null && NexusGitHubFile.ReadFailureMessage(openFailure.Stage,openFailure.Failure)==
        "Lettura non disponibile. Nessun dato copiato. NEXUS_READ_ResponseOpenError_NoData",
        "Nexus response open failure classified without exception message or raw HRESULT");
    var readFault=new NexusFixtureFaultStream(fixtureBytes,true,false);
    var readFailure=NexusGitHubFile.ReadResponseContent(()=>Task.FromResult<Stream>(readFault),
        fixtureBytes.Length,()=>true,CancellationToken.None).GetAwaiter().GetResult();
    Verify(readFailure.Stage==NexusGitHubFile.ReadStage.ResponseReadError && readFailure.Failure==NexusGitHubFile.ReadFailureKind.Io &&
        readFailure.Json is null && readFault.Disposed,
        "Nexus response read error classified, stream disposed, no payload");
    // The same declared-plus-one read pattern distinguishes a first-call
    // SDK exception, partial-body continuation and exact-length EOF probe.
    foreach(var (faultRead,chunkSize,stage) in new[] {
        (1,fixtureBytes.Length,NexusGitHubFile.ReadStage.ResponseReadError),
        (2,1,NexusGitHubFile.ReadStage.ResponseReadContinuationError),
        (2,fixtureBytes.Length,NexusGitHubFile.ReadStage.ResponseEofError)
    }) {
        var fault=new NexusFixtureReadSequence(fixtureBytes,chunkSize,faultRead);
        var failure=NexusGitHubFile.ReadResponseContent(()=>Task.FromResult<Stream>(fault),
            fixtureBytes.Length,()=>true,CancellationToken.None).GetAwaiter().GetResult();
        Verify(failure.Stage==stage && failure.Failure==NexusGitHubFile.ReadFailureKind.InvalidComObject &&
            failure.Json is null && fault.Disposed && fault.Reads==faultRead &&
            NexusGitHubFile.ReadFailureMessage(failure.Stage,failure.Failure)==
                "Lettura non disponibile. Nessun dato copiato. NEXUS_READ_"+stage+"_InvalidComObject",
            "Nexus read diagnostic distinguishes exact invocation phase; no private exception text");
    }
    using var invalidCount=new NexusFixtureReadSequence(fixtureBytes,fixtureBytes.Length,0,true);
    Verify(NexusGitHubFile.ReadBoundedResponse(invalidCount,fixtureBytes.Length,CancellationToken.None).Failure==
            NexusGitHubFile.ReadFailureKind.InvalidReadCount && invalidCount.Reads==1,
        "Nexus impossible read count is rejected without another read");
    using var tooShort=new MemoryStream(new byte[1]);
    using var tooLong=new MemoryStream(new byte[4]);
    Verify(NexusGitHubFile.ReadBoundedResponse(tooShort,2,CancellationToken.None).Failure==NexusGitHubFile.ReadFailureKind.ShortBody &&
        NexusGitHubFile.ReadBoundedResponse(tooLong,2,CancellationToken.None).Failure==NexusGitHubFile.ReadFailureKind.ExcessBody &&
        tooLong.Position==3 &&
        NexusGitHubFile.ReadBoundedResponse(tooShort,0,CancellationToken.None).Failure==NexusGitHubFile.ReadFailureKind.InvalidDeclaredLength,
        "Nexus length diagnostics retain exact byte and EOF bounds");
    Verify(NexusGitHubFile.ReadFailure(NexusGitHubFile.ReadStage.ResponseReadError,
            new NotSupportedException("fixture private message")).Failure==NexusGitHubFile.ReadFailureKind.Unsupported &&
        NexusGitHubFile.ReadFailure(NexusGitHubFile.ReadStage.ResponseReadError,
            new ArgumentException("fixture private message")).Failure==NexusGitHubFile.ReadFailureKind.InvalidArgument &&
        NexusGitHubFile.ReadFailure(NexusGitHubFile.ReadStage.ResponseReadError,
            new InvalidCastException("fixture private message")).Failure==NexusGitHubFile.ReadFailureKind.InvalidCast &&
        NexusGitHubFile.ReadFailure(NexusGitHubFile.ReadStage.ResponseReadError,
            new InvalidOperationException("fixture private message")).Failure==NexusGitHubFile.ReadFailureKind.InvalidOperation,
        "Nexus finite SDK/stream exception classes are not flattened into Other");
    var disposeFault=new NexusFixtureFaultStream(fixtureBytes,false,true);
    var disposeFailure=NexusGitHubFile.ReadResponseContent(()=>Task.FromResult<Stream>(disposeFault),
        fixtureBytes.Length,()=>true,CancellationToken.None).GetAwaiter().GetResult();
    Verify(disposeFailure.Stage==NexusGitHubFile.ReadStage.ResponseDisposeError && disposeFailure.Failure==NexusGitHubFile.ReadFailureKind.InvalidOperation &&
        disposeFailure.Json is null && disposeFault.Disposed,
        "Nexus response dispose error denies previously read payload");
    var currentFault=new NexusFixtureFaultStream(fixtureBytes,false,false);
    var currentFailure=NexusGitHubFile.ReadResponseContent(()=>Task.FromResult<Stream>(currentFault),
        fixtureBytes.Length,()=>throw new ObjectDisposedException("fixture"),CancellationToken.None).GetAwaiter().GetResult();
    Verify(currentFailure.Stage==NexusGitHubFile.ReadStage.ReadError && currentFailure.Failure==NexusGitHubFile.ReadFailureKind.Disposed &&
        currentFailure.Json is null && currentFault.Disposed && currentFault.Reads==0,
        "Nexus response current check error classified without reading");
    var stageSuccessStream=new NexusFixtureFaultStream(fixtureBytes,false,false);
    var stageSuccess=NexusGitHubFile.ReadResponseContent(()=>Task.FromResult<Stream>(stageSuccessStream),
        fixtureBytes.Length,()=>true,CancellationToken.None).GetAwaiter().GetResult();
    Verify(stageSuccess.Stage==NexusGitHubFile.ReadStage.Content && stageSuccess.Failure==NexusGitHubFile.ReadFailureKind.None &&
        stageSuccess.Json==fixtureJson && stageSuccessStream.Disposed,
        "Nexus response normal open/read/dispose outcome unchanged");
    // Event-time capture: opening belongs to the confirmed response event;
    // exact navigation completion and live authorization independently gate publication.
    var eventLease=new NexusGitHubFile.ReadFlight<bool>();
    int eventOpens=0;
    Func<Task<Stream>> eventOpen=()=>{eventOpens++;return Task.FromResult<Stream>(new MemoryStream(fixtureBytes));};
    var deniedEvent=new NexusGitHubFile.EventCapture(request,()=>false,CancellationToken.None);
    Verify(!deniedEvent.BeginResponse(request,fixtureBytes.Length,eventOpen,()=>true,eventLease) &&
        deniedEvent.Completion.GetAwaiter().GetResult().Stage==NexusGitHubFile.ReadStage.Stale && eventOpens==0,
        "Nexus event capture denied without explicit owner authority");
    var wrongEvent=new NexusGitHubFile.EventCapture(request,()=>true,CancellationToken.None);
    Verify(!wrongEvent.BeginResponse(request with {ApiUrl=url+"x"},fixtureBytes.Length,eventOpen,()=>true,eventLease) &&
        eventOpens==0 && wrongEvent.Completion.GetAwaiter().GetResult().Json is null,
        "Nexus event capture wrong exact reference never opens");
    var staleEvent=new NexusGitHubFile.EventCapture(request,()=>true,CancellationToken.None);
    Verify(!staleEvent.BeginResponse(request,fixtureBytes.Length,eventOpen,()=>false,eventLease) &&
        eventOpens==0,"Nexus event capture wrong navigation identity never opens");
    var unboundedEvent=new NexusGitHubFile.EventCapture(request,()=>true,CancellationToken.None);
    Verify(!unboundedEvent.BeginResponse(request,NexusGitHubFile.MaxJsonChars+1,eventOpen,()=>true,eventLease) &&
        eventOpens==0 && unboundedEvent.Completion.GetAwaiter().GetResult().Stage==NexusGitHubFile.ReadStage.ResponseMetadata,
        "Nexus event capture missing or oversized metadata never opens");
    var badNavigation=new NexusGitHubFile.EventCapture(request,()=>true,CancellationToken.None);
    badNavigation.NavigationCompleted(request,false);
    Verify(!badNavigation.BeginResponse(request,fixtureBytes.Length,eventOpen,()=>true,eventLease) &&
        eventOpens==0,"Nexus event capture redirect or failed exact navigation never opens");

    var firstNav=new NexusGitHubFile.EventCapture(request,()=>true,CancellationToken.None);
    firstNav.NavigationCompleted(request,true);
    Verify(!firstNav.Completion.IsCompleted,"Nexus exact navigation alone cannot publish");
    Verify(firstNav.BeginResponse(request,fixtureBytes.Length,eventOpen,()=>true,eventLease) && eventOpens==1,
        "Nexus opens authorized response immediately at event");
    Verify(firstNav.Completion.WaitAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult().Json==fixtureJson,
        "Nexus navigation-before-response order publishes exact bounded body");
    Verify(SpinWait.SpinUntil(()=>!eventLease.IsBusy,2000),"Nexus event lease settles");

    var firstResponse=new NexusGitHubFile.EventCapture(request,()=>true,CancellationToken.None);
    Verify(firstResponse.BeginResponse(request,fixtureBytes.Length,eventOpen,()=>true,eventLease) && eventOpens==2,
        "Nexus response-before-navigation opens once");
    Verify(SpinWait.SpinUntil(()=>!eventLease.IsBusy,2000) && !firstResponse.Completion.IsCompleted,
        "Nexus body alone never publishes before exact navigation");
    firstResponse.NavigationCompleted(request,true);
    Verify(firstResponse.Completion.GetAwaiter().GetResult().Json==fixtureJson,
        "Nexus response-before-navigation order publishes exact bounded body");

    var delayedOpen=new TaskCompletionSource<Stream>(TaskCreationOptions.RunContinuationsAsynchronously);
    var duplicateStream=new NexusFixtureFaultStream(fixtureBytes,false,false);
    var duplicateEvent=new NexusGitHubFile.EventCapture(request,()=>true,CancellationToken.None);
    Verify(duplicateEvent.BeginResponse(request,fixtureBytes.Length,()=>{eventOpens++;return delayedOpen.Task;},()=>true,eventLease) &&
        !duplicateEvent.BeginResponse(request,fixtureBytes.Length,eventOpen,()=>true,eventLease) && eventOpens==3 &&
        duplicateEvent.Completion.GetAwaiter().GetResult().Stage==NexusGitHubFile.ReadStage.Stale,
        "Nexus duplicate matching response invalidates capture without a second open");
    var anotherCapture=new NexusGitHubFile.EventCapture(request,()=>true,CancellationToken.None);
    Verify(!anotherCapture.BeginResponse(request,fixtureBytes.Length,eventOpen,()=>true,eventLease) &&
        anotherCapture.Completion.GetAwaiter().GetResult().Stage==NexusGitHubFile.ReadStage.LeaseBusy && eventOpens==3,
        "Nexus abandoned open retains the shared native lease");
    delayedOpen.SetResult(duplicateStream);
    Verify(SpinWait.SpinUntil(()=>!eventLease.IsBusy,2000) && duplicateStream.Disposed && duplicateStream.Reads==0,
        "Nexus stale open disposed without reading after duplicate");

    var revokedOpen=new TaskCompletionSource<Stream>(TaskCreationOptions.RunContinuationsAsynchronously);
    var revokedStream=new NexusFixtureFaultStream(fixtureBytes,false,false);
    var eventGroup=new NexusGroup();int[] eventLive=[51,52];
    Verify(eventGroup.Select(eventLive,eventLive) && eventGroup.ReplaceIntents(52,request.Repository,[NexusGroup.Scope.AuditRead],eventLive),
        "Nexus event test exact distinct recipient intent granted");
    var eventTicket=eventGroup.PrepareFileAudit(51,52,request,eventLive)!;
    Verify(eventTicket is not null,"Nexus event test owner can bind exact file ticket before navigation");
    var revokedEvent=new NexusGitHubFile.EventCapture(request,()=>eventGroup.FileAuditCurrent(eventTicket,eventLive),CancellationToken.None);
    Verify(revokedEvent.BeginResponse(request,fixtureBytes.Length,()=>{eventOpens++;return revokedOpen.Task;},()=>true,eventLease),
        "Nexus owner ticket initially current");
    eventGroup.RevokeIntents(52,request.Repository,eventLive);
    revokedOpen.SetResult(revokedStream);
    Verify(revokedEvent.Completion.WaitAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult().Stage==NexusGitHubFile.ReadStage.Stale &&
        SpinWait.SpinUntil(()=>!eventLease.IsBusy,2000) && revokedStream.Disposed && revokedStream.Reads==0,
        "Nexus revoked recipient during open cannot read or receive a body");

    using var eventCancel=new CancellationTokenSource();
    var canceledOpen=new TaskCompletionSource<Stream>(TaskCreationOptions.RunContinuationsAsynchronously);
    var canceledEventStream=new NexusFixtureFaultStream(fixtureBytes,false,false);
    var canceledEvent=new NexusGitHubFile.EventCapture(request,()=>true,eventCancel.Token);
    Verify(canceledEvent.BeginResponse(request,fixtureBytes.Length,()=>{eventOpens++;return canceledOpen.Task;},()=>true,eventLease),
        "Nexus cancel fixture native open starts");
    eventCancel.Cancel();
    Verify(eventLease.IsBusy && !canceledEvent.Completion.IsCompleted,"Nexus timeout does not release unfinished native open");
    canceledOpen.SetResult(canceledEventStream);
    Verify(canceledEvent.Completion.WaitAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult().Stage==NexusGitHubFile.ReadStage.Timeout &&
        SpinWait.SpinUntil(()=>!eventLease.IsBusy,2000) && canceledEventStream.Disposed && canceledEventStream.Reads==0 && eventOpens==5,
        "Nexus canceled response cannot read or publish and actual lease settles");

    var uncertainLease=new NexusGitHubFile.ReadFlight<bool>();
    var uncertainStream=new NexusFixtureFaultStream(fixtureBytes,false,true);
    var uncertainEvent=new NexusGitHubFile.EventCapture(request,()=>true,CancellationToken.None);
    uncertainEvent.NavigationCompleted(request,true);
    Verify(uncertainEvent.BeginResponse(request,fixtureBytes.Length,()=>Task.FromResult<Stream>(uncertainStream),
        ()=>true,uncertainLease)&&uncertainEvent.Completion.WaitAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult().Stage==
        NexusGitHubFile.ReadStage.ResponseDisposeError&&uncertainStream.Disposed&&uncertainLease.IsUncertain&&uncertainLease.IsBusy,
        "Nexus failed native disposal rejects body and poisons shared lease");
    int deniedAfterDispose=0;
    var deniedAfterFault=new NexusGitHubFile.EventCapture(request,()=>true,CancellationToken.None);
    Verify(!deniedAfterFault.BeginResponse(request,fixtureBytes.Length,()=>{
        deniedAfterDispose++;return Task.FromResult<Stream>(new MemoryStream(fixtureBytes));
    },()=>true,uncertainLease)&&deniedAfterFault.Completion.GetAwaiter().GetResult().Stage==NexusGitHubFile.ReadStage.LeaseBusy&&
        deniedAfterDispose==0,"Nexus no new native event after uncertain disposal");

    var revokedFailureLease=new NexusGitHubFile.ReadFlight<bool>();
    var revokedFailureOpen=new TaskCompletionSource<Stream>(TaskCreationOptions.RunContinuationsAsynchronously);
    var revokedFailureStream=new NexusFixtureFaultStream(fixtureBytes,false,true);
    var revokedFailureAuthority=true;
    using var revokedFailureCancel=new CancellationTokenSource();
    var revokedFailureEvent=new NexusGitHubFile.EventCapture(request,()=>revokedFailureAuthority,revokedFailureCancel.Token);
    Verify(revokedFailureEvent.BeginResponse(request,fixtureBytes.Length,()=>revokedFailureOpen.Task,()=>true,revokedFailureLease),
        "Nexus starts authorized open before revocation fixture");
    revokedFailureAuthority=false;revokedFailureCancel.Cancel();
    Verify(revokedFailureLease.IsBusy&&!revokedFailureLease.IsUncertain,
        "Nexus revoked unfinished open is still owned");
    revokedFailureOpen.SetResult(revokedFailureStream);
    var revokedFailure=revokedFailureEvent.Completion.WaitAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
    Verify(revokedFailure.Stage==NexusGitHubFile.ReadStage.Timeout&&revokedFailure.Json is null&&
        revokedFailureStream.Disposed&&revokedFailureStream.Reads==0&&revokedFailureLease.IsUncertain&&
        revokedFailureLease.IsBusy&&revokedFailureLease.TryBegin(()=>Task.FromResult(true)) is null,
        "Nexus cancellation/revocation cannot mask uncertainty of later failed disposal");

    var readyBody=new NexusGitHubFile.ReadOutcome(NexusGitHubFile.ReadStage.Content,fixtureJson);
    using var deliveryDeadline=new CancellationTokenSource();
    // Model the completed result followed by a delayed UI continuation.
    deliveryDeadline.Cancel();
    var lateDelivery=NexusGitHubFile.ValidateCaptureDelivery(readyBody,true,true,
        deliveryDeadline.IsCancellationRequested,false);
    Verify(lateDelivery.Stage==NexusGitHubFile.ReadStage.Timeout && lateDelivery.Json is null,
        "Nexus deadline after result creation but before UI delivery discards body");
    Verify(NexusGitHubFile.ValidateCaptureDelivery(readyBody,true,true,true,true).Stage==NexusGitHubFile.ReadStage.Stale &&
        NexusGitHubFile.ValidateCaptureDelivery(readyBody,true,false,false,false).Stage==NexusGitHubFile.ReadStage.Stale &&
        NexusGitHubFile.ValidateCaptureDelivery(readyBody,true,true,false,false).Json==fixtureJson,
        "Nexus delivery rechecks owner cancellation and final exact document");
    var classified=NexusGitHubFile.ValidateCaptureDelivery(openFailure,true,false,true,false);
    Verify(classified.Stage==NexusGitHubFile.ReadStage.ResponseOpenError &&
        classified.Failure==NexusGitHubFile.ReadFailureKind.NoData && classified.Json is null,
        "Nexus internal abort cancellation preserves finite prior error classification");

    // Finite stale-origin evidence is diagnostic only: same refusal stage,
    // no body and no overwrite of an already observed origin at delivery.
    foreach(var origin in new[]{NexusGitHubFile.ReadFailureKind.SourceAuthority,
        NexusGitHubFile.ReadFailureKind.PendingAuthority,
        NexusGitHubFile.ReadFailureKind.HiddenOrDisposed,
        NexusGitHubFile.ReadFailureKind.AuthenticationBlocked,
        NexusGitHubFile.ReadFailureKind.ResponseIdentity,
        NexusGitHubFile.ReadFailureKind.ResponseMethod,
        NexusGitHubFile.ReadFailureKind.ResponseStatus,
        NexusGitHubFile.ReadFailureKind.ResponseEvent,
        NexusGitHubFile.ReadFailureKind.NavigationRejected,
        NexusGitHubFile.ReadFailureKind.RequestRejected,
        NexusGitHubFile.ReadFailureKind.CompletionIdentity,
        NexusGitHubFile.ReadFailureKind.NavigationNotSent,
        NexusGitHubFile.ReadFailureKind.CaptureCancelled,
        NexusGitHubFile.ReadFailureKind.ReadAuthority,
        NexusGitHubFile.ReadFailureKind.EventAuthority,
        NexusGitHubFile.ReadFailureKind.PublishIdentity}) {
        var denied=NexusGitHubFile.Stale(origin);
        Verify(denied.Stage==NexusGitHubFile.ReadStage.Stale && denied.Json is null &&
            NexusGitHubFile.ReadFailureMessage(denied.Stage,denied.Failure)==
                "Lettura non disponibile. Nessun dato copiato. NEXUS_READ_Stale_"+origin &&
            NexusGitHubFile.ValidateCaptureDelivery(denied with {Json=fixtureJson},false,false,true,true)==denied,
            "Nexus stale origin finite message and no late body");
    }
    Verify(NexusGitHubFile.ValidateCaptureDelivery(readyBody,false,false,false,false).Failure==NexusGitHubFile.ReadFailureKind.SourceAuthority &&
        NexusGitHubFile.ValidateCaptureDelivery(readyBody,true,false,false,false).Failure==NexusGitHubFile.ReadFailureKind.CompletionIdentity &&
        NexusGitHubFile.ValidateCaptureDelivery(readyBody,true,true,false,true).Failure==NexusGitHubFile.ReadFailureKind.CaptureCancelled &&
        NexusGitHubFile.StaleAtDelivery(openFailure,NexusGitHubFile.ReadFailureKind.SourceAuthority).Stage==NexusGitHubFile.ReadStage.Stale,
        "Nexus previously stale delivery rejection preserved with finite cause");

    var file=NexusGitHubFile.ParseEvidence(request,Fixture(safeBytes));
    Verify(file is not null && file.Text=="class Organizer { }\n" && file.Bytes==safeBytes.Length &&
        NexusGitHubFile.Packet(file).Contains("Path: src/example.cs\n") && NexusGitHubFile.Packet(file).EndsWith(file.Text), "Nexus file exact bytes, identity and owner preview packet");
    Verify(NexusGitHubFile.ParseEvidence(request,Fixture(safeBytes,sha:new string('a',40))) is null &&
        NexusGitHubFile.ParseEvidence(request,Fixture(safeBytes,refUrl:url.Replace(commit,new string('b',40)))) is null &&
        NexusGitHubFile.ParseEvidence(request,Fixture(safeBytes,path:"other.cs")) is null &&
        NexusGitHubFile.ParseEvidence(request,Fixture(safeBytes,size:7)) is null &&
        NexusGitHubFile.ParseEvidence(request,Fixture(safeBytes,type:"symlink")) is null,
        "Nexus file rejects mismatched blob, ref, path, byte count and symlink");
    Verify(NexusGitHubFile.ParseEvidence(request,Fixture(Encoding.UTF8.GetBytes("token = dummy-secret-value"))) is null &&
        NexusGitHubFile.ParseEvidence(request,Fixture(Encoding.UTF8.GetBytes("text\u202e"))) is null &&
        NexusGitHubFile.ParseEvidence(request,Fixture(new byte[]{255})) is null &&
        NexusGitHubFile.ParseEvidence(request,Fixture(new byte[NexusGitHubFile.MaxFileBytes+1])) is null &&
        NexusGitHubFile.ParseEvidence(request,new string('x',NexusGitHubFile.MaxJsonChars+1)) is null &&
        NexusGitHubFile.ParseEvidence(request,"{invalid") is null &&
        NexusGitHubFile.ParseEvidence(request,Fixture(safeBytes).Insert(1,"\"type\":\"file\",")) is null,
        "Nexus file rejects secret, bidi, invalid UTF8, oversized, malformed and duplicate fields");
    var group=new NexusGroup();int[] live=[41,42,43];
    Verify(group.Select(live,live) && group.PrepareFileAudit(41,42,request,live) is null,"Nexus file default no recipient permission");
    Verify(group.ReplaceIntents(42,request.Repository,[NexusGroup.Scope.AuditRead],live),"Nexus file exact recipient intent");
    var ticket=group.PrepareFileAudit(41,42,request,live)!;
    Verify(ticket is not null && group.FileAuditCurrent(ticket,live) && group.PrepareFileAudit(41,43,request,live) is null &&
        group.PrepareFileAudit(42,42,request,live) is null,"Nexus file source and recipient distinct and scoped");
    group.RevokeIntents(42,request.Repository,live);group.ReplaceIntents(42,request.Repository,[NexusGroup.Scope.AuditRead],live);
    Verify(!group.FileAuditCurrent(ticket,live),"Nexus file revoked and regranted ticket cannot revive");
    var fresh=group.PrepareFileAudit(41,42,request,live)!;
    Verify(group.SetLabel(42,NexusGroup.Alias.Gemini,live) && !group.FileAuditCurrent(fresh,live),"Nexus file recipient relabel invalidates preview");
    fresh=group.PrepareFileAudit(41,42,request,live)!;
    Verify(!group.FileAuditCurrent(fresh,[42,43]),"Nexus file source close invalidates preview");

    // Batch fixture models explicit retention of existing isolated capture
    // results across source tab closure, without new network or clipboard.
    NexusGitHubFile.Request BatchRequest(string path,string? refCommit=null) =>
        NexusGitHubFile.ParseApi("https://api.github.com/repos/"+request.Repository+"/contents/"+path+"?ref="+(refCommit??commit))!;
    string BatchJson(NexusGitHubFile.Request item,string content) {
        var data=Encoding.UTF8.GetBytes(content);
        var prefix=Encoding.ASCII.GetBytes($"blob {data.Length}\0");
        var hash=Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(prefix.Concat(data).ToArray())).ToLowerInvariant();
        return System.Text.Json.JsonSerializer.Serialize(new{type="file",path=item.Path,name=item.Path.Split('/').Last(),
            encoding="base64",size=data.Length,sha=hash,content=Convert.ToBase64String(data),url=item.ApiUrl,
            html_url="https://github.com/"+item.Repository+"/blob/"+item.Commit+"/"+item.Path});
    }
    const int batchRecipient=62;
    var fileBatch=new NexusGroup();int[] batchLive=[61,batchRecipient,63];
    var batchFirst=BatchRequest("src/a.cs");var batchSecond=BatchRequest("src/b.cs");
    Verify(fileBatch.Select(batchLive,batchLive) &&
        !fileBatch.BeginFileBatch(batchRecipient,request.Repository,commit,true,batchLive) &&
        fileBatch.ReplaceIntents(batchRecipient,request.Repository,[NexusGroup.Scope.AuditRead],batchLive) &&
        fileBatch.ReplaceIntents(63,request.Repository,[NexusGroup.Scope.AuditRead],batchLive) &&
        !fileBatch.BeginFileBatch(batchRecipient,request.Repository,commit,false,batchLive) &&
        fileBatch.BeginFileBatch(batchRecipient,request.Repository,commit,true,batchLive),
        "Nexus batch requires explicit public confirmation and exact recipient intent");
    var oldBatchTicket=fileBatch.PrepareFileAudit(61,batchRecipient,batchFirst,batchLive)!;
    fileBatch.ClearFileBatch();
    Verify(fileBatch.BeginFileBatch(batchRecipient,request.Repository,commit,true,batchLive) &&
        !fileBatch.AppendFileBatch(oldBatchTicket,BatchJson(batchFirst,"a\nb\n"),true,batchLive) &&
        fileBatch.PrepareFileBatchPreview(batchLive)==null &&
        fileBatch.ConfirmFileBatchCopy(null,true,batchLive)==null &&
        fileBatch.FileBatchCitation(null,"src/a.cs",1,1,batchLive)==null,
        "Nexus batch A-clear-B ignores stale consent and null preview");
    var batchTicket=fileBatch.PrepareFileAudit(61,batchRecipient,batchFirst,batchLive)!;
    var verifiedEvidence=NexusGitHubFile.ParseEvidence(batchFirst,BatchJson(batchFirst,"a\nb\n"))!;
    Verify(!fileBatch.AppendVerifiedFileBatch(batchTicket,verifiedEvidence with { Text="modified" },true,batchLive) &&
        !fileBatch.AppendVerifiedFileBatch(batchTicket,verifiedEvidence with { BlobSha=new string('a',40) },true,batchLive) &&
        !fileBatch.AppendVerifiedFileBatch(batchTicket,verifiedEvidence,false,batchLive) &&
        fileBatch.PrepareFileBatchPreview(batchLive)==null,
        "Nexus batch rejects altered parsed evidence and absent retention consent");
    var wrongRecipientTicket=fileBatch.PrepareFileAudit(61,63,batchFirst,batchLive)!;
    var wrongCommitTicket=fileBatch.PrepareFileAudit(61,batchRecipient,BatchRequest(batchFirst.Path,new string('b',40)),batchLive)!;
    Verify(!fileBatch.AppendFileBatch(batchTicket,BatchJson(batchFirst,"a\nb\n"),false,batchLive) &&
        !fileBatch.AppendFileBatch(wrongRecipientTicket,BatchJson(batchFirst,"a\nb\n"),true,batchLive) &&
        !fileBatch.AppendFileBatch(wrongCommitTicket,BatchJson(wrongCommitTicket.Request,"a\nb\n"),true,batchLive) &&
        !fileBatch.AppendFileBatch(batchTicket,BatchJson(batchFirst,"token = dummy-secret-value"),true,batchLive) &&
        fileBatch.PrepareFileBatchPreview(batchLive)==null,
        "Nexus batch rejects missing retention consent, wrong recipient/commit and secret content");
    Verify(fileBatch.AppendFileBatch(batchTicket,BatchJson(batchFirst,"a\nb\n"),true,batchLive) &&
        !fileBatch.AppendFileBatch(batchTicket,BatchJson(batchFirst,"a\nb\n"),true,batchLive),
        "Nexus batch retains one exact unique verified file");
    var beforeAppend=fileBatch.PrepareFileBatchPreview(batchLive)!;
    var staleSourceTicket=fileBatch.PrepareFileAudit(61,batchRecipient,batchSecond,batchLive)!;
    fileBatch.Forget(61);batchLive=[batchRecipient,63,64];
    Verify(!fileBatch.AppendFileBatch(staleSourceTicket,BatchJson(batchSecond,"c\r\nd"),true,batchLive) &&
        fileBatch.Select([batchRecipient,63,64],batchLive),"Nexus batch old source ticket cannot append after closure");
    var secondTicket=fileBatch.PrepareFileAudit(64,batchRecipient,batchSecond,batchLive)!;
    Verify(fileBatch.AppendFileBatch(secondTicket,BatchJson(batchSecond,"c\r\nd"),true,batchLive),
        "Nexus batch retains verified same-commit evidence across new isolated source");
    var batchPreview=fileBatch.PrepareFileBatchPreview(batchLive)!;
    Verify(batchPreview is { Files:2, Recipient:batchRecipient } && batchPreview.PacketBytes==Encoding.UTF8.GetByteCount(batchPreview.Packet) &&
        batchPreview.Packet.Contains("copertura parziale, totale repository sconosciuto") &&
        batchPreview.Packet.Contains("src/a.cs · righe 1-2") && batchPreview.Packet.Contains("src/b.cs · righe 1-2") &&
        batchPreview.Packet.Contains("L1: a\nL2: b\n") && batchPreview.Packet.Contains("L1: c\nL2: d\n") &&
        fileBatch.ConfirmFileBatchCopy(beforeAppend,true,batchLive)==null &&
        fileBatch.ConfirmFileBatchCopy(batchPreview,false,batchLive)==null &&
        fileBatch.ConfirmFileBatchCopy(batchPreview with { Packet="modified" },true,batchLive)==null &&
        fileBatch.ConfirmFileBatchCopy(batchPreview,true,batchLive)==batchPreview.Packet,
        "Nexus batch manifest, line coverage and immutable exact owner-confirmed preview");
    Verify(fileBatch.FileBatchCitation(batchPreview,"src/a.cs",1,2,batchLive)=="a\nb" &&
        fileBatch.FileBatchCitation(batchPreview,"src/b.cs",2,2,batchLive)=="d" &&
        fileBatch.FileBatchCitation(batchPreview,"src/A.cs",1,1,batchLive)==null &&
        fileBatch.FileBatchCitation(batchPreview,"src/a.cs",0,1,batchLive)==null &&
        fileBatch.FileBatchCitation(batchPreview,"src/a.cs",2,1,batchLive)==null &&
        fileBatch.FileBatchCitation(batchPreview,"src/a.cs",1,3,batchLive)==null &&
        fileBatch.FileBatchCitation(beforeAppend,"src/a.cs",1,1,batchLive)==null,
        "Nexus batch citations resolve only exact current path and valid original line range");
    fileBatch.RevokeIntents(batchRecipient,request.Repository,batchLive);
    fileBatch.ReplaceIntents(batchRecipient,request.Repository,[NexusGroup.Scope.AuditRead],batchLive);
    Verify(fileBatch.PrepareFileBatchPreview(batchLive)==null && fileBatch.ConfirmFileBatchCopy(batchPreview,true,batchLive)==null,
        "Nexus batch local intent revoke/regrant invalidates stored batch");
    Verify(fileBatch.BeginFileBatch(batchRecipient,request.Repository,commit,true,batchLive),"Nexus batch fresh explicit collection");
    for(int i=0;i<NexusGroup.MaxFileBatchFiles+1;i++) {
        var item=BatchRequest($"src/small{i}.cs");
        var permit=fileBatch.PrepareFileAudit(64,batchRecipient,item,batchLive)!;
        Verify(fileBatch.AppendFileBatch(permit,BatchJson(item,"small"),true,batchLive)==(i<NexusGroup.MaxFileBatchFiles),
            "Nexus batch file-count limit without silent eviction");
    }
    var sixFiles=fileBatch.PrepareFileBatchPreview(batchLive)!;
    Verify(sixFiles.Files==NexusGroup.MaxFileBatchFiles && fileBatch.SetLabel(batchRecipient,NexusGroup.Alias.Gemini,batchLive) &&
        fileBatch.ConfirmFileBatchCopy(sixFiles,true,batchLive)==null,"Nexus batch recipient relabel clears retained evidence");
    Verify(fileBatch.BeginFileBatch(batchRecipient,request.Repository,commit,true,batchLive),"Nexus batch byte-limit fixture begins");
    for(int i=0;i<4;i++) {
        var item=BatchRequest($"src/large{i}.cs");
        var permit=fileBatch.PrepareFileAudit(64,batchRecipient,item,batchLive)!;
        Verify(fileBatch.AppendFileBatch(permit,BatchJson(item,new string('x',NexusGitHubFile.MaxFileBytes)),true,batchLive)==(i<3),
            "Nexus complete packet byte limit refuses overflow");
    }
    var cappedBatch=fileBatch.PrepareFileBatchPreview(batchLive)!;
    Verify(cappedBatch.Files==3 && cappedBatch.PacketBytes<=NexusGroup.MaxFileBatchPacketBytes &&
        fileBatch.ConfirmFileBatchCopy(cappedBatch,true,[63,64])==null,"Nexus batch recipient closure invalidates capped packet");

    // Planned public-file batch: selection itself is never evidence, file
    // authority, a transport call, or a clipboard operation.
    var planned=new NexusGroup();int[] plannedLive=[71,72,73];
    const int plannedRecipient=72;
    const string paths="src/a.cs\r\nsrc/b.cs\r\n";
    Verify(planned.Select(plannedLive,plannedLive) &&
        planned.PrepareFileBatchPlanSelection(plannedRecipient,request.Repository,commit,paths,plannedLive)==null &&
        planned.ReplaceIntents(plannedRecipient,request.Repository,[NexusGroup.Scope.AuditRead],plannedLive),
        "Nexus plan requires exact recipient audit intent");
    foreach(var bad in new[]{"","src/a.cs\nsrc/a.cs","src/a.cs\n\nsrc/b.cs","src/a.cs\rsrc/b.cs","src/../b.cs","src/.env","src/api-key.cs",
        "src/a.cs?token=fixture"," src/a.cs","src/a.cs\n"+string.Join("\n",Enumerable.Range(0,6).Select(i=>$"src/{i}.cs")),
        new string('x',NexusGroup.MaxPlannedPathsChars+1)})
        Verify(NexusGroup.ParsePlannedFileRequests(request.Repository,commit,bad)==null,"Nexus rejects entire invalid or overlong plan");
    Verify(NexusGroup.ParsePlannedFileRequests(request.Repository,"main",paths)==null &&
        NexusGroup.ParsePlannedFileRequests("https://example.com",commit,paths)==null &&
        NexusGroup.ParsePlannedFileRequests(request.Repository,commit,paths) is { Count:2 },
        "Nexus plan only accepts exact immutable bounded references");
    var cancelled=planned.PrepareFileBatchPlanSelection(plannedRecipient,request.Repository,commit,paths,plannedLive)!;
    planned.CancelFileBatchPlanSelection(cancelled);
    Verify(!planned.BeginPlannedFileBatch(cancelled,true,plannedLive),"Nexus plan cancellation invalidates consent selection");
    var revokedPlan=planned.PrepareFileBatchPlanSelection(plannedRecipient,request.Repository,commit,paths,plannedLive)!;
    planned.RevokeIntents(plannedRecipient,request.Repository,plannedLive);
    planned.ReplaceIntents(plannedRecipient,request.Repository,[NexusGroup.Scope.AuditRead],plannedLive);
    Verify(!planned.BeginPlannedFileBatch(revokedPlan,true,plannedLive),"Nexus plan revoke/regrant before confirmation denies old selection");
    var selection=planned.PrepareFileBatchPlanSelection(plannedRecipient,request.Repository,commit,paths,plannedLive)!;
    Verify(!planned.BeginPlannedFileBatch(selection,false,plannedLive) && !planned.HasFileBatch(plannedLive) &&
        planned.BeginPlannedFileBatch(selection,true,plannedLive) &&
        !planned.BeginPlannedFileBatch(selection,true,plannedLive),"Nexus plan explicit single-use confirmation");
    var plannedPreview=planned.PreparePlannedFileBatch(plannedLive)!;
    var planFirst=BatchRequest("src/a.cs");var planSecond=BatchRequest("src/b.cs");
    Verify(plannedPreview is { Selected:2,Verified:0 } && plannedPreview.Manifest.Contains("totale repository sconosciuto") &&
        plannedPreview.Manifest.Contains("src/a.cs · non letto, non verificato") &&
        plannedPreview.PendingPaths=="src/a.cs\nsrc/b.cs" &&
        planned.PrepareFileBatchPreview(plannedLive)==null &&
        planned.PreparePlannedFile(plannedPreview,planFirst.Path,false,plannedLive)==null &&
        planned.PreparePlannedFile(plannedPreview,"src/unselected.cs",true,plannedLive)==null &&
        planned.PreparePlannedFile(plannedPreview,planFirst.Path,true,plannedLive)==planFirst,
        "Nexus plan selection only prepares exact pending reference without evidence");
    var unselected=BatchRequest("src/unselected.cs");
    var unselectedTicket=planned.PrepareFileAudit(71,plannedRecipient,unselected,plannedLive)!;
    var plannedTicket=planned.PrepareFileAudit(71,plannedRecipient,planFirst,plannedLive)!;
    Verify(!planned.PlannedRetentionAllowed(plannedRecipient,unselected,plannedLive) &&
        !planned.AppendFileBatch(unselectedTicket,BatchJson(unselected,"unselected"),true,plannedLive) &&
        planned.PlannedRetentionAllowed(plannedRecipient,planFirst,plannedLive) &&
        !planned.AppendFileBatch(plannedTicket,BatchJson(planFirst,"first"),false,plannedLive) &&
        planned.AppendFileBatch(plannedTicket,BatchJson(planFirst,"first"),true,plannedLive) &&
        !planned.PlannedRetentionAllowed(plannedRecipient,planFirst,plannedLive),
        "Nexus plan retains only explicitly authorized verified pending paths");
    var planPartial=planned.PrepareFileBatchPreview(plannedLive)!;
    var planProgress=planned.PreparePlannedFileBatch(plannedLive)!;
    Verify(planProgress is {Selected:2,Verified:1} && planProgress.PendingPaths==planSecond.Path &&
        planPartial.Packet.Contains("Piano scelto da te: 1/2 file selezionati verificati") &&
        planPartial.Packet.Contains("src/b.cs · non letto, non verificato") &&
        planPartial.Packet.Contains("copertura parziale, totale repository sconosciuto") &&
        !planPartial.Packet.Contains("src/b.cs · righe") &&
        planned.FileBatchCitation(planPartial,planSecond.Path,1,1,plannedLive)==null &&
        planned.ConfirmFileBatchCopy(planPartial,false,plannedLive)==null &&
        planned.PreparePlannedFile(plannedPreview,planSecond.Path,true,plannedLive)==null &&
        planned.PreparePlannedFile(planProgress,planSecond.Path,true,plannedLive)==planSecond,
        "Nexus plan partial coverage is explicit and unread paths are not evidence");
    planned.Forget(71);plannedLive=[plannedRecipient,73,74];
    Verify(planned.Select(plannedLive,plannedLive) && planned.PreparePlannedFileBatch(plannedLive)==planProgress,
        "Nexus plan and verified evidence survive old source closing, not recipient revocation");
    var secondPlanTicket=planned.PrepareFileAudit(74,plannedRecipient,planSecond,plannedLive)!;
    Verify(planned.AppendFileBatch(secondPlanTicket,BatchJson(planSecond,"second"),true,plannedLive),
        "Nexus plan next source still requires exact file ticket and retention");
    var completePlan=planned.PrepareFileBatchPreview(plannedLive)!;
    Verify(completePlan.Packet.Contains("Piano scelto da te: 2/2 file selezionati verificati") &&
        completePlan.Packet.Contains("totale repository sconosciuto") &&
        planned.ConfirmFileBatchCopy(planPartial,true,plannedLive)==null &&
        planned.ConfirmFileBatchCopy(completePlan,true,plannedLive)==completePlan.Packet &&
        planned.PreparePlannedFileBatch(plannedLive) is { PendingPaths:"" },
        "Nexus all selected paths does not mean repository-wide coverage");
    planned.RevokeIntents(plannedRecipient,request.Repository,plannedLive);
    planned.ReplaceIntents(plannedRecipient,request.Repository,[NexusGroup.Scope.AuditRead],plannedLive);
    Verify(planned.PreparePlannedFileBatch(plannedLive)==null &&
        planned.PreparePlannedFile(planProgress,planSecond.Path,true,plannedLive)==null &&
        !planned.BeginPlannedFileBatch(selection,true,plannedLive) &&
        planned.ConfirmFileBatchCopy(completePlan,true,plannedLive)==null,
        "Nexus plan revocation clears selection, evidence and pending reference");
    string largePlanPaths=string.Join("\n",Enumerable.Range(0,4).Select(i=>$"src/large{i}.cs"));
    var largePlan=planned.PrepareFileBatchPlanSelection(plannedRecipient,request.Repository,commit,largePlanPaths,plannedLive)!;
    Verify(planned.BeginPlannedFileBatch(largePlan,true,plannedLive),"Nexus planned packet byte cap fixture");
    for(int i=0;i<4;i++) {
        var item=BatchRequest($"src/large{i}.cs");
        var permit=planned.PrepareFileAudit(74,plannedRecipient,item,plannedLive)!;
        Verify(planned.AppendFileBatch(permit,BatchJson(item,new string('x',NexusGitHubFile.MaxFileBytes)),true,plannedLive)==(i<3),
            "Nexus planned packet rejects overflow including plan manifest bytes");
    }
    var largePreview=planned.PrepareFileBatchPreview(plannedLive)!;
    Verify(largePreview.Files==3 && largePreview.PacketBytes==Encoding.UTF8.GetByteCount(largePreview.Packet) &&
        largePreview.PacketBytes<=NexusGroup.MaxFileBatchPacketBytes &&
        planned.SetLabel(plannedRecipient,NexusGroup.Alias.Gemini,plannedLive) &&
        planned.PreparePlannedFileBatch(plannedLive)==null &&
        planned.ConfirmFileBatchCopy(largePreview,true,plannedLive)==null,
        "Nexus planned cap exact and recipient relabel clears plan");

}

await NexusGitHubTreeIndexTests.Run(Verify);
NexusGitHubTreeBrowserPlanTests.Run(Verify);
NexusLocalContextArchiveTests.Run(Verify);

sealed class NexusFixtureFaultStream(byte[] bytes,bool readFault,bool disposeFault) : MemoryStream(bytes) {
    internal bool Disposed { get; private set; }
    internal int Reads { get; private set; }
    public override int Read(byte[] buffer,int offset,int count) {
        Reads++;
        if (readFault) throw new IOException("fixture read error");
        return base.Read(buffer,offset,count);
    }
    protected override void Dispose(bool disposing) {
        Disposed=true;base.Dispose(disposing);
        if (disposeFault) throw new InvalidOperationException("fixture dispose error");
    }
}

sealed class NexusFixtureReadSequence(byte[] bytes,int chunkSize,int faultRead,bool invalidCount=false) : MemoryStream(bytes) {
    internal bool Disposed { get; private set; }
    internal int Reads { get; private set; }
    public override int Read(byte[] buffer,int offset,int count) {
        Reads++;
        if (Reads==faultRead) throw new System.Runtime.InteropServices.InvalidComObjectException("fixture private message");
        if (invalidCount) return count+1;
        return base.Read(buffer,offset,Math.Min(count,chunkSize));
    }
    protected override void Dispose(bool disposing) {Disposed=true;base.Dispose(disposing);}
}

sealed class NexusFixtureOffsetZeroStream(byte[] bytes,int chunkSize,bool falseEof=false,Action? onRead=null) : Stream {
    internal bool Disposed { get; private set; }
    internal int Reads { get; private set; }
    internal int NonZeroOffsets { get; private set; }
    internal int BytesRead { get; private set; }
    internal int EofReads { get; private set; }
    internal int MaxRequested { get; private set; }
    internal int LastRequested { get; private set; }
    public override bool CanRead => !Disposed;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position {get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
    public override void Flush()=>throw new NotSupportedException();
    public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();
    public override void SetLength(long value)=>throw new NotSupportedException();
    public override void Write(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
    public override int Read(byte[] buffer,int offset,int count) {
        Reads++;LastRequested=count;MaxRequested=Math.Max(MaxRequested,count);
        if (offset!=0) {NonZeroOffsets++;throw new NotImplementedException("fixture nonzero destination offset");}
        if (count<=0 || count>buffer.Length) throw new ArgumentOutOfRangeException(nameof(count));
        if (BytesRead==bytes.Length) {
            if (falseEof) throw new NotImplementedException("fixture EOF not implemented");
            EofReads++;return 0;
        }
        var actual=Math.Min(count,Math.Min(chunkSize,bytes.Length-BytesRead));
        Buffer.BlockCopy(bytes,BytesRead,buffer,0,actual);
        BytesRead+=actual;onRead?.Invoke();return actual;
    }
    protected override void Dispose(bool disposing) {Disposed=true;base.Dispose(disposing);}
}
