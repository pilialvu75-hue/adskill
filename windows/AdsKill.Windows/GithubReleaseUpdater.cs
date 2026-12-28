using System.Diagnostics;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AdsKill.Windows;

/// <summary>Checks public GitHub releases and verifies downloaded ZIP or Setup bytes.
/// Setup execution remains an explicit, separate user action.</summary>
public static class GithubReleaseUpdater
{
    public sealed record SetupAsset(string Tag, string Url, string Sha256, long Size);
    public sealed record ReleaseInfo(string Tag, string? Url, string? Sha256, SetupAsset? Setup = null);
    private const long MaxSetupBytes = 512L * 1024 * 1024;
    private const string CurrentTag = "adskill-windows-v0.2.3-beta16";
    private const string ReleasePrefix = "https://github.com/pilialvu75-hue/adskill/releases/download/";
    private static readonly Regex TagSyntax = new(
        @"^adskill-windows-v(?<v>\d+\.\d+\.\d+)(?:-beta(?<beta>\d+))?$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static Uri? GetSetupReleasePage(string? tag = null)
    {
        tag ??= CurrentTag;
        if (tag != tag.Trim() || Parse(tag) is null) return null;
        return new Uri("https://github.com/pilialvu75-hue/adskill/releases/tag/"
            + Uri.EscapeDataString(tag));
    }

    private static (Version v, int beta)? Parse(string tag)
    {
        var match = TagSyntax.Match(tag);
        if (!match.Success || !Version.TryParse(match.Groups["v"].Value, out var version))
            return null;
        if (!match.Groups["beta"].Success) return (version, 0);
        return int.TryParse(match.Groups["beta"].Value, out int beta) && beta > 0
            ? (version, beta) : null;
    }

    // The UI uses the actual assembly informational version, not a second
    // manually maintained beta label. Strip only build metadata (commit SHA).
    internal static string DisplayVersion(string? productVersion)
    {
        var version = productVersion?.Split('+', 2)[0] ?? "";
        var parsed = Parse("adskill-windows-v" + version);
        return parsed is { } value
            ? value.beta == 0 ? value.v.ToString() : $"{value.v} beta {value.beta}"
            : "versione non disponibile";
    }

    public static bool IsNewer(string tag, string installed = CurrentTag)
    {
        var candidate = Parse(tag);
        var current = Parse(installed);
        if (candidate is null || current is null) return false;
        var numeric = candidate.Value.v.CompareTo(current.Value.v);
        if (numeric != 0) return numeric > 0;
        if (candidate.Value.beta == 0) return current.Value.beta != 0;
        return current.Value.beta != 0 && candidate.Value.beta > current.Value.beta;
    }

    // One shared client for every operation (check, ZIP and Setup download all
    // used identical timeout/headers): creating and disposing an HttpClient per
    // operation can exhaust sockets under repeated use. HttpClient is
    // thread-safe for sends; headers are set once here and never mutated.
    // Never dispose this instance.
    private static readonly HttpClient Client = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
        client.DefaultRequestHeaders.UserAgent.Add(
            new ProductInfoHeaderValue("AdsKillWindows", "0.2"));
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static async Task<ReleaseInfo?> CheckAsync(CancellationToken cancellationToken)
    {
        using var response = await Client.GetAsync(
            "https://api.github.com/repos/pilialvu75-hue/adskill/releases?per_page=30",
            cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var doc = await JsonDocument.ParseAsync(stream,
            cancellationToken: cancellationToken);
        return SelectUpdate(doc.RootElement);
    }

    public static ReleaseInfo? SelectUpdate(JsonElement releases)
    {
        ReleaseInfo? result = null;
        foreach (var release in releases.EnumerateArray())
        {
            if (release.GetProperty("draft").GetBoolean()) continue;
            var tag = release.GetProperty("tag_name").GetString() ?? "";
            if (!IsNewer(tag)) continue;
            var exactName = PackageBaseName(tag) + ".zip";
            string? zipUrl = null;
            string? zipDigest = null;
            SetupAsset? setup = null;
            foreach (var asset in release.GetProperty("assets").EnumerateArray())
            {
                var name = asset.GetProperty("name").GetString();
                var url = asset.GetProperty("browser_download_url").GetString() ?? "";
                var digest = asset.TryGetProperty("digest", out var field)
                    ? field.GetString() ?? "" : "";
                if (!Regex.IsMatch(digest, @"\Asha256:[a-fA-F0-9]{64}\z")) continue;
                var hash = digest.Substring(7).ToLowerInvariant();
                if (name == exactName &&
                    url.StartsWith(ReleasePrefix + tag + "/", StringComparison.OrdinalIgnoreCase)) {
                    zipUrl = url;
                    zipDigest = hash;
                }
                if (name == PackageBaseName(tag) + "-Setup.exe" &&
                    asset.TryGetProperty("size", out var sizeField) && sizeField.ValueKind == JsonValueKind.Number &&
                    sizeField.TryGetInt64(out var size)) {
                    var candidate = new SetupAsset(tag, url, hash, size);
                    if (SetupIsTrusted(candidate)) setup = candidate;
                }
            }
            if ((zipUrl is not null || setup is not null) && (result is null || IsNewer(tag, result.Tag)))
                result = new ReleaseInfo(tag, zipUrl, zipDigest, setup);
        }
        return result;
    }

    public static async Task<string> DownloadAsync(ReleaseInfo release,
        CancellationToken cancellationToken)
    {
        var url = release.Url ?? "";
        var digest = release.Sha256 ?? "";
        if (!IsNewer(release.Tag)
            || !url.StartsWith(ReleasePrefix + release.Tag + "/",
                StringComparison.OrdinalIgnoreCase)
            || !Regex.IsMatch(digest, "^[a-f0-9]{64}$"))
            throw new InvalidDataException("Release non verificabile.");
        var filename = Path.GetFileName(new Uri(url).AbsolutePath);
        if (filename != "AdsKill-Windows-v" +
            release.Tag.Substring("adskill-windows-v".Length) + "-win-x64.zip")
            throw new InvalidDataException("Archivio non riconosciuto.");
        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AdsKill", "updates");
        Directory.CreateDirectory(directory);
        var finalPath = Path.Combine(directory, filename);
        var tempPath = finalPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using var response = await Client.GetAsync(url,
                HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();
            await using (var input =
                await response.Content.ReadAsStreamAsync(cancellationToken))
            await using (var output = new FileStream(tempPath, FileMode.CreateNew,
                FileAccess.Write, FileShare.None, 81920, useAsync: true))
                await input.CopyToAsync(output, cancellationToken);
            string actual;
            await using (var check = File.OpenRead(tempPath))
                actual = Convert.ToHexString(await SHA256.HashDataAsync(
                    check, cancellationToken)).ToLowerInvariant();
            if (!CryptographicOperations.FixedTimeEquals(
                Convert.FromHexString(actual), Convert.FromHexString(digest)))
                throw new InvalidDataException("SHA-256 errato; download rifiutato.");
            File.Move(tempPath, finalPath, overwrite:true);
            return finalPath;
        }
        finally
        {
            // Best-effort temp cleanup: must not mask the download result or
            // its exception; a leftover .tmp in the updates folder is harmless.
            try { if (File.Exists(tempPath)) File.Delete(tempPath); }
            catch (IOException ex) { Debug.WriteLine("Update temp cleanup: " + ex.Message); }
        }
    }

    private static string PackageBaseName(string tag) =>
        "AdsKill-Windows-v" + tag.Substring("adskill-windows-v".Length) + "-win-x64";

    private static string SetupName(string tag) => PackageBaseName(tag) + "-Setup.exe";

    public static bool SetupIsTrusted(SetupAsset setup) =>
        setup.Tag == setup.Tag.Trim() && IsNewer(setup.Tag) &&
        setup.Size > 0 && setup.Size <= MaxSetupBytes &&
        Regex.IsMatch(setup.Sha256, @"\A[a-f0-9]{64}\z") &&
        setup.Url == ReleasePrefix + setup.Tag + "/" + SetupName(setup.Tag);

    private static string SetupTarget(SetupAsset setup)
    {
        if (!SetupIsTrusted(setup)) throw new InvalidDataException("Setup non verificabile.");
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(local)) throw new IOException("Profilo Windows non disponibile.");
        return Path.Combine(local, "AdsKill", "updates", SetupName(setup.Tag));
    }

    private const string InternetZone = "[ZoneTransfer]\r\nZoneId=3\r\n";
    private static string ZoneText(SetupAsset setup) => InternetZone + "HostUrl=" + setup.Url + "\r\n";

    public static async Task VerifySetupContentAsync(Stream input, SetupAsset setup,
        CancellationToken cancellationToken)
    {
        if (!SetupIsTrusted(setup) || input.Length != setup.Size)
            throw new InvalidDataException("Dimensione del Setup non valida.");
        var digest = await SHA256.HashDataAsync(input, cancellationToken);
        if (!CryptographicOperations.FixedTimeEquals(digest, Convert.FromHexString(setup.Sha256)))
            throw new InvalidDataException("SHA-256 del Setup errato.");
    }

    public static async Task<string> DownloadSetupAsync(SetupAsset setup, CancellationToken cancellationToken)
    {
        var path = SetupTarget(setup);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using var response = await Client.GetAsync(setup.Url, HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            response.EnsureSuccessStatusCode();
            var origin = response.RequestMessage?.RequestUri;
            if (origin?.Scheme != Uri.UriSchemeHttps ||
                origin.Host is not ("github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com"))
                throw new InvalidDataException("Origine del Setup non verificabile.");
            if (response.Content.Headers.ContentLength is long length && length != setup.Size)
                throw new InvalidDataException("Dimensione annunciata del Setup non valida.");
            await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken))
            await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                81920, useAsync: true))
            {
                var buffer = new byte[81920];
                long total = 0;
                int read;
                while ((read = await input.ReadAsync(buffer.AsMemory(), cancellationToken)) > 0) {
                    total += read;
                    if (total > setup.Size) throw new InvalidDataException("Setup più grande del previsto.");
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                }
            }
            await using (var input = File.OpenRead(temp))
                await VerifySetupContentAsync(input, setup, cancellationToken);
            // Browser downloads are marked as Internet files. Do not lose that
            // protection when doing the download inside the app instead.
            await File.WriteAllTextAsync(temp + ":Zone.Identifier", ZoneText(setup), cancellationToken);
            if (await File.ReadAllTextAsync(temp + ":Zone.Identifier", cancellationToken) != ZoneText(setup))
                throw new IOException("Impossibile conservare la protezione dei download Windows.");
            File.Move(temp, path, overwrite: true);
            return path;
        }
        finally
        {
            // Best-effort temp cleanup, as in DownloadAsync: never mask the
            // Setup download result or its exception.
            try { if (File.Exists(temp)) File.Delete(temp); }
            catch (IOException ex) { Debug.WriteLine("Setup temp cleanup: " + ex.Message); }
        }
    }

    internal static async Task LaunchVerifiedSetupAsync(SetupAsset setup, string path,
        CancellationToken cancellationToken)
    {
        var expected = SetupTarget(setup);
        if (HostsElevation.IsElevated() || !StringComparer.OrdinalIgnoreCase.Equals(expected, path) ||
            File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("Percorso del Setup non autorizzato.");
        // Deny mutation/replacement until Windows has been handed the file.
        await using var input = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        await VerifySetupContentAsync(input, setup, cancellationToken);
        if (await File.ReadAllTextAsync(path + ":Zone.Identifier", cancellationToken) != ZoneText(setup))
            throw new IOException("Protezione Windows del download non verificabile.");
        cancellationToken.ThrowIfCancellationRequested();
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo {
            FileName = path,
            UseShellExecute = true
        });
    }
}
