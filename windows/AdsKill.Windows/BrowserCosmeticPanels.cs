using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;

namespace AdsKill.Windows;

// Pure, bounded local state. Deliberately only the site currently being
// qualified; unrelated pages, auth routes, queries and private audit tabs
// cannot activate this first cosmetic feature.
internal static class BrowserCosmeticPanels
{
    internal sealed record Rule(string Kind, string Tag, string Slot);
    internal sealed record Receipt(string Status, Rule? Rule);
    internal readonly record struct PickGeometry(int X,int Y,int Width,int Height,int Dpi,double Zoom)
    {
        internal bool Usable=>Width>=100&&Height>=100&&Dpi>0&&double.IsFinite(Zoom)&&Zoom>0;
        internal bool Matches(PickGeometry other)=>Usable&&other.Usable&&this==other;
    }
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

    internal static bool IsManualKind(string? kind)=>kind is "adskeeper-manual" or "adskeeper-shadow" or "adskeeper-shadow-creative";
    internal static bool Valid(Rule? rule) => rule is not null &&
        (rule.Kind is "adskeeper" or "adskeeper-wrapper" or "adskeeper-manual" or "adskeeper-shadow" or "adskeeper-shadow-creative" or "labeled") &&
        (rule.Kind is "adskeeper" or "adskeeper-wrapper" or "adskeeper-manual" or "adskeeper-shadow" or "adskeeper-shadow-creative" ? rule.Tag == "DIV" : rule.Tag is "DIV" or "SECTION" or "ASIDE") &&
        rule.Slot is { Length: >= 1 and <= 12 } && rule.Slot.All(char.IsAsciiDigit);

    internal static Receipt? Parse(string? json)
    {
        if (json is null || json.Length > 512) return null;
        try {
            var result = JsonSerializer.Deserialize<Receipt>(json, Json);
            if (result is null || result.Status is not ("preview" or "hidden" or "none" or "ambiguous" or "unavailable" or "changed" or "restored" or "obstructed"))
                return null;
            return result.Status is "preview" or "hidden"
                ? Valid(result.Rule) ? result : null
                : result.Rule is null ? result : null;
        } catch (JsonException) { return null; }
    }

    // Separate read-only response; never pass diagnostic strings into rules or storage.
    internal sealed record DiagnosticAncestor(string Tag,string Position,bool Neutral,string Children,string Protection);
    internal sealed record DiagnosticRow(string Marker,string Tag,string Position,string Geometry,string Reject,
        string Protection,bool Numeric,bool Duplicate,DiagnosticAncestor[] Ancestors,string Wrapper,string ManualWrapper,string ShadowWrapper,string ShadowMetadata,string CreativeWrapper,
        string LightShape,string CloseShape,string BootstrapShape,string RootShape,string CardShape,string ContextShape,
        string AnchorShape,string HeaderShape,string CardVisibility,string LocalLoaderShape);
    internal sealed record Diagnostic(string Status,string Loader,int Count,bool Truncated,DiagnosticRow[] Rows);
    private static readonly JsonSerializerOptions DiagnosticJson = new(Json) {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
    private static bool DiagnosticTag(string? s)=>s is "DIV" or "SPAN" or "SECTION" or "ASIDE" or "IFRAME" or "BODY"
        or "MAIN" or "ARTICLE" or "HEADER" or "FOOTER" or "NAV" or "DIALOG" or "OTHER";
    private static bool DiagnosticPosition(string? s)=>s is "fixed" or "sticky" or "static" or "relative" or "absolute" or "other";
    private static bool DiagnosticProtection(string? s)=>s is "none" or "marker" or "frame" or "media" or "form" or "semantic" or "uninspected";
    private static bool WrapperReason(string? s)=>s is "not_applicable" or "topology" or "protected" or "limit" or "unknown" or "creative" or "close" or "marker_geometry" or "outer_geometry" or "card_geometry" or "creative_geometry" or "close_geometry" or "shape_ok" or "tag" or "extra_button" or "branch" or "foreign_image" or "text_limit" or "close_text" or "outside_text" or "presentation" or "shadow_topology" or "shadow_close" or "shadow_bootstrap" or "shadow_root" or "shadow_metadata" or "shadow_tag" or "shadow_interactive" or "shadow_branch" or "shadow_visual";
    private static bool MetadataReason(string? s)=>s is "not_applicable" or "changed" or "style0_tag" or "style0_attrs" or "style0_id" or "style0_class" or "style0_type" or "style0_rect" or "style0_display" or "style1_tag" or "style1_attrs" or "style1_id" or "style1_class" or "style1_type" or "style1_rect" or "style1_display" or "style2_tag" or "style2_attrs" or "style2_id" or "style2_class" or "style2_type" or "style2_rect" or "style2_display" or "script_tag" or "script_attrs" or "script_type" or "script_charset" or "script_async" or "script_source_scheme" or "script_source_host" or "script_source_path" or "script_source_length" or "script_source_query" or "script_source_digits_over" or "script_text" or "script_rect" or "script_display";
    private static bool LightReason(string? s)=>s is "not_applicable" or "limit" or "full_exact_loader" or "full_other_loader" or "close_marker_init" or "close_marker" or "marker_only" or "other";
    private static bool CloseBootstrapReason(string? s)=>s is "not_applicable" or "exact" or "other" or "missing";
    private static bool RootReason(string? s)=>s is "not_applicable" or "missing_or_closed" or "root_children" or "container_identity" or "container_children" or "known_metadata" or "style_other";
    private static bool CardReason(string? s)=>s is "not_applicable" or "contents" or "group" or "teaser" or "card" or "image_text" or "known_type_w" or "known_teaser" or "other_variant";
    private static bool ContextReason(string? s)=>s is "not_applicable" or "script_shape" or "known_endpoint" or "other_endpoint";
    private static bool AnchorReason(string? s)=>s is "not_applicable" or "limit" or "protected_or_interactive" or "known_vendor" or "idealmedia_endpoint" or "foreign" or "other";
    private static bool HeaderReason(string? s)=>s is "not_applicable" or "empty" or "adchoices_marker" or "other";
    private static bool CardVisibilityReason(string? s)=>s is "not_applicable" or "hidden" or "small" or "offscreen" or "large" or "bounded";
    private static bool LocalLoaderReason(string? s)=>s is "not_applicable" or "limit" or "absent" or "multiple" or "invalid" or "exact" or "same_loader_host" or "context_endpoint" or "other_https" or "other";
    internal static Diagnostic? ParseDiagnostic(string? json)
    {
        if(json is null || json.Length>4096)return null;
        try {
            var d=JsonSerializer.Deserialize<Diagnostic>(json,DiagnosticJson);
            if(d is null || d.Status!="diagnostic" || d.Loader is not ("exact" or "multiple" or "query" or "fragment" or "shape" or "other" or "none")
                || d.Count is <0 or >96 || d.Rows is null || d.Rows.Length>4
                || !(d.Rows.Length==Math.Min(d.Count,4) && d.Truncated==(d.Count>d.Rows.Length) ||
                     d.Count==96 && d.Truncated && d.Rows.Length==0))return null;
            foreach(var r in d.Rows){
                if(r is null || r.Marker is not ("widget" or "widget_id" or "labeled" or "vendor_frame")
                   || !DiagnosticTag(r.Tag) || !DiagnosticPosition(r.Position)
                   || r.Geometry is not ("hidden" or "small" or "offscreen" or "large" or "bounded")
                   || r.Reject is not ("marker" or "loader" or "protected_self" or "protected_descendant" or "scan_limit"
                       or "protected_marker" or "protected_attr" or "parent_topology" or "position" or "visibility"
                       or "hidden" or "small" or "offscreen" or "large" or "shape_ok")
                   || !WrapperReason(r.Wrapper) || !WrapperReason(r.ManualWrapper) || !WrapperReason(r.ShadowWrapper) || !WrapperReason(r.CreativeWrapper)
                   || !MetadataReason(r.ShadowMetadata) || (r.ShadowWrapper=="shadow_metadata")!=(r.ShadowMetadata!="not_applicable")
                   || !LightReason(r.LightShape) || !CloseBootstrapReason(r.CloseShape) || !CloseBootstrapReason(r.BootstrapShape)
                   || !RootReason(r.RootShape) || !CardReason(r.CardShape) || !ContextReason(r.ContextShape)
                   || !AnchorReason(r.AnchorShape) || !HeaderReason(r.HeaderShape) || !CardVisibilityReason(r.CardVisibility) || !LocalLoaderReason(r.LocalLoaderShape)
                   || (r.Marker!="widget"&&(r.LightShape!="not_applicable"||r.CloseShape!="not_applicable"||r.BootstrapShape!="not_applicable"||
                     r.RootShape!="not_applicable"||r.CardShape!="not_applicable"||r.ContextShape!="not_applicable"||
                     r.AnchorShape!="not_applicable"||r.HeaderShape!="not_applicable"||r.CardVisibility!="not_applicable"||r.LocalLoaderShape!="not_applicable"))
                   || !DiagnosticProtection(r.Protection) || r.Ancestors is null || r.Ancestors.Length>4)return null;
                foreach(var n in r.Ancestors)
                    if(n is null || !DiagnosticTag(n.Tag) || !DiagnosticPosition(n.Position) ||
                       n.Children is not ("zero" or "one" or "many") || !DiagnosticProtection(n.Protection))return null;
            }
            return d;
        }catch(JsonException){return null;}
    }
    // Render only previously checked enum values. No source JSON, IDs, page
    // addresses, slot values, text or DOM fragments may reach the local dialog.
    internal static string DiagnosticText(Diagnostic d)
    {
        var b=new StringBuilder("Solo osservazione locale. Nessuna pubblicità nascosta, nessuna memoria modificata, nessun invio.\n");
        b.Append($"loader={d.Loader}; markers={d.Count}; limitato={(d.Truncated?"si":"no")}\n");
        for(int i=0;i<d.Rows.Length;i++){
            var r=d.Rows[i];
            b.Append($"\n#{i+1} {r.Marker} {r.Tag}/{r.Position} geometry={r.Geometry}\n");
            b.Append($"reject={r.Reject}; protection={r.Protection}; numeric={(r.Numeric?"si":"no")}; duplicate={(r.Duplicate?"si":"no")}\n");
            b.Append($"wrapper={r.Wrapper}; manual={r.ManualWrapper}; shadow={r.ShadowWrapper}\n");
            b.Append($"creative={r.CreativeWrapper}\n");
            if(r.ShadowWrapper=="shadow_metadata")b.Append($"metadata={r.ShadowMetadata}\n");
            b.Append("parents: ");
            b.Append(string.Join(" > ",r.Ancestors.Select(n=>$"{n.Tag}/{n.Position}({(n.Neutral?"neutral":"not-neutral")},{n.Children},{n.Protection})")));
            b.Append('\n');
            if(r.Marker=="widget")b.Append($"light={r.LightShape}; close={r.CloseShape}; bootstrap={r.BootstrapShape}; local_loader={r.LocalLoaderShape}\nroot={r.RootShape}; card={r.CardShape}; context={r.ContextShape}\nanchors={r.AnchorShape}; header={r.HeaderShape}; card_visibility={r.CardVisibility}\n");
        }
        return b.ToString();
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
                    !Valid(new(parts[1],parts[2],parts[3])) || IsManualKind(parts[1]) || !rules.TryAdd(parts[0],new(parts[1],parts[2],parts[3])))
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
            if (EligibleOrigin(origin+"/") != origin || (rule is not null && (!Valid(rule)||IsManualKind(rule.Kind)))) return false;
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

    // Manual selection is a separate rule family. Exact canonical numbered
    // siblings of one public reader series share a local digest; no other
    // series or legacy origin-wide rule can acquire the manual privilege.
    internal static string? ManualScope(string page)
    {
        if(EligibleOrigin(page) is not { } origin || origin is not ("https://manhuaplus.com" or "https://www.manhuaplus.com") ||
            !Uri.TryCreate(page,UriKind.Absolute,out var uri) ||
            !Regex.IsMatch(uri.AbsolutePath,@"^/manga/[A-Za-z0-9._~-]{1,128}/chapter[-_][0-9][0-9A-Za-z._-]{0,23}/?$",RegexOptions.CultureInvariant))return null;
        var series=Regex.Replace(uri.AbsolutePath,@"/chapter[-_][0-9][0-9A-Za-z._-]{0,23}/?$","/chapter-*",RegexOptions.CultureInvariant);
        return origin+"|"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(series))).ToLowerInvariant();
    }

    internal sealed class ManualStore(string path)
    {
        private static readonly object Gate=new();
        private static bool ScopeValid(string scope)=>Regex.IsMatch(scope,@"^https://(?:www\.)?manhuaplus\.com\|[a-f0-9]{64}$",RegexOptions.CultureInvariant);
        private static bool RuleValid(Rule? rule)=>Valid(rule)&&IsManualKind(rule!.Kind);
        private Dictionary<string,Rule> Read()
        {
            var result=new Dictionary<string,Rule>(StringComparer.Ordinal);
            if(!File.Exists(path)||new FileInfo(path).Length>8192)return result;
            foreach(string line in File.ReadLines(path)){
                var parts=line.Split('|');
                if(parts.Length!=5||!ScopeValid(parts[0]+"|"+parts[1])||
                   !RuleValid(new(parts[2],parts[3],parts[4]))||
                   !result.TryAdd(parts[0]+"|"+parts[1],new(parts[2],parts[3],parts[4]))||result.Count>48)
                    return new(StringComparer.Ordinal);
            }
            return result;
        }
        internal Rule? Get(string page)
        {
            if(ManualScope(page) is not { } scope)return null;
            lock(Gate){try{return Read().GetValueOrDefault(scope);}
                catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){return null;}}
        }
        internal bool Set(string page,Rule? rule)
        {
            if(ManualScope(page) is not { } scope||(rule is not null&&!RuleValid(rule)))return false;
            lock(Gate){
                try{
                    var rules=Read();
                    if(rule is null){if(!rules.Remove(scope))return true;}
                    else{if(!rules.ContainsKey(scope)&&rules.Count>=48)return false;rules[scope]=rule;}
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    var temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                    try{File.WriteAllLines(temporary,rules.Select(x=>string.Join('|',x.Key,x.Value.Kind,x.Value.Tag,x.Value.Slot)));
                        File.Move(temporary,path,overwrite:true);}
                    finally{if(File.Exists(temporary))File.Delete(temporary);}
                    return true;
                }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){return false;}
            }
        }
    }
}
