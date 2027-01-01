using System.Text.Json;
using System.Text.RegularExpressions;

namespace AdsKill.Windows;

// Pure, bounded local state. Deliberately only the site currently being
// qualified; unrelated pages, auth routes, queries and private audit tabs
// cannot activate this first cosmetic feature.
internal static class BrowserCosmeticPanels
{
    internal sealed record Rule(string Kind, string Tag, string Slot);
    internal sealed record Receipt(string Status, Rule? Rule);
    internal static readonly JsonSerializerOptions Json = new() {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    internal static string? EligibleOrigin(string? address)
    {
        if (address is null || SavedSites.Page(address) != address ||
            !BrowserAddress.TryAddress(address, out var u) || u is null ||
            u.IdnHost is not ("manhuaplus.com" or "www.manhuaplus.com") ||
            Regex.IsMatch(u.AbsolutePath, @"(?:^|[/._-])(?:error|warning|payment|checkout|subscribe|subscription|consent|cookie|captcha|privacy|admin|profile|settings|register|signup|sign-up|verify)(?:$|[/._-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            return null;
        return BrowserAddress.Origin(u);
    }

    internal static bool Valid(Rule? rule) => rule is not null &&
        (rule.Kind is "adskeeper" or "labeled") &&
        (rule.Kind == "adskeeper" ? rule.Tag == "DIV" : rule.Tag is "DIV" or "SECTION" or "ASIDE") &&
        rule.Slot is { Length: >= 1 and <= 12 } && rule.Slot.All(char.IsAsciiDigit);

    internal static Receipt? Parse(string? json)
    {
        if (json is null || json.Length > 512) return null;
        try {
            var result = JsonSerializer.Deserialize<Receipt>(json, Json);
            if (result is null || result.Status is not ("preview" or "hidden" or "none" or "ambiguous" or "unavailable" or "changed" or "restored"))
                return null;
            return result.Status is "preview" or "hidden"
                ? Valid(result.Rule) ? result : null
                : result.Rule is null ? result : null;
        } catch (JsonException) { return null; }
    }

    // One explicit rule per exact HTTPS origin, at most the two approved
    // ManhuaPlus origins. Store no URL path, page text, selector, or frame data.
    internal sealed class Store(string path)
    {
        private static readonly object Gate = new();
        private Dictionary<string, Rule> Read()
        {
            var rules = new Dictionary<string,Rule>(StringComparer.Ordinal);
            if (!File.Exists(path) || new FileInfo(path).Length > 512) return rules;
            foreach (var line in File.ReadLines(path)) {
                var parts=line.Split('|');
                if (parts.Length != 4 || EligibleOrigin(parts[0]+"/") != parts[0] ||
                    !Valid(new(parts[1],parts[2],parts[3])) || !rules.TryAdd(parts[0],new(parts[1],parts[2],parts[3])))
                    return new(StringComparer.Ordinal);
            }
            return rules;
        }

        internal Rule? Get(string origin)
        {
            lock(Gate) {
                try { return Read().GetValueOrDefault(origin); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
            }
        }

        internal bool Set(string origin, Rule? rule)
        {
            if (EligibleOrigin(origin+"/") != origin || (rule is not null && !Valid(rule))) return false;
            lock(Gate) {
                try {
                    var rules=Read();
                    if (rule is null) {
                        if (!rules.Remove(origin)) return true;
                    } else rules[origin]=rule;
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    string temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                    try {
                        File.WriteAllLines(temporary,rules.Select(x=>string.Join('|',x.Key,x.Value.Kind,x.Value.Tag,x.Value.Slot)));
                        File.Move(temporary,path,overwrite:true);
                    } finally { if(File.Exists(temporary)) File.Delete(temporary); }
                    return true;
                } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
            }
        }
    }
}
