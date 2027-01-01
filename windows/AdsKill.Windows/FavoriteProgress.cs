using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AdsKill.Windows;

// Deliberately narrow Windows counterpart of Android's explicitly opted-in
// reader chapter grammar. Existing ordinary bookmarks remain byte-for-byte
// unchanged. No browsing history or cross-origin tracking is introduced.
internal static class FavoriteProgress
{
    private static readonly Regex Chapter = new(
        @"\A/manga/([a-z][a-z0-9]{0,30}(?:-[a-z0-9]{1,30}){1,8})/chapter-([1-9][0-9]{0,4})(?:[-.]([1-9][0-9]{0,2}))?/?\z",
        RegexOptions.CultureInvariant);
    private sealed record Point(string Origin,string Series,int Chapter,int Part);
    private static Point? Parse(string? page)
    {
        if (page is null || page.Length > 350 || SavedSites.Page(page) != page ||
            !BrowserAddress.TryAddress(page,out var uri) || uri!.AbsoluteUri != page ||
            !Regex.IsMatch(uri.IdnHost,@"\A[a-z][a-z0-9.-]*\.[a-z]{2,}\z",RegexOptions.CultureInvariant) ||
            new[]{".lan",".arpa"}.Any(suffix=>uri.IdnHost.EndsWith(suffix,StringComparison.Ordinal)) ||
            uri.IdnHost is "aivexus.pages.dev" or "cloudflareaccess.com" ||
            uri.IdnHost.EndsWith(".cloudflareaccess.com",StringComparison.Ordinal)) return null;
        var match=Chapter.Match(uri.AbsolutePath);
        return match.Success ? new(BrowserAddress.Origin(uri),match.Groups[1].Value,
            int.Parse(match.Groups[2].Value,CultureInfo.InvariantCulture),
            match.Groups[3].Success?int.Parse(match.Groups[3].Value,CultureInfo.InvariantCulture):0):null;
    }
    private static bool Same(Point? a,Point? b)=>a is not null&&b is not null&&a.Origin==b.Origin&&a.Series==b.Series;
    internal static bool Supported(string? page)=>Parse(page) is not null;
    internal static bool SameSeries(string? first,string? second)=>Same(Parse(first),Parse(second));
    internal static bool AtOrAfter(string first,string point) {
        var a=Parse(first);var b=Parse(point);
        return Same(a,b)&&(b!.Chapter>a!.Chapter||b.Chapter==a.Chapter&&b.Part>=a.Part);
    }
    internal static bool Next(string from,string to) {
        var a=Parse(from);var b=Parse(to);
        return Same(a,b)&&((b!.Chapter==a!.Chapter&&b.Part==a.Part+1)||
            (b.Chapter==a.Chapter+1&&b.Part<=1)||
            (a.Part==0&&b.Chapter==a.Chapter&&b.Part>0)||
            (a.Chapter==b.Chapter&&a.Part==1&&b.Part==6&&
                a.Origin is "https://manhuaplus.com" or "https://manhuaplus.top" or "https://www.manhuaplus.com" or "https://www.manhuaplus.top")||
            (b.Part==0&&b.Chapter==a.Chapter+2));
    }

    internal sealed record Entry(string Original,string Last,string Revision);
    internal sealed class Store(string savedPath,string pointPath)
    {
        private const int MaxBytes=65536, MaxRecords=40;
        private SavedSites Saved=>new(savedPath);
        private Dictionary<string,Entry> ReadAll()
        {
            if (!File.Exists(pointPath)) return new(StringComparer.Ordinal);
            Entry[]? parsed;
            try {
                using var input=new FileStream(pointPath,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
                if(input.Length>MaxBytes)throw new IOException("Avanzamento non valido.");
                var bytes=new byte[(int)input.Length];
                input.ReadExactly(bytes);
                if(input.ReadByte()!=-1)throw new IOException("Avanzamento non valido.");
                parsed=JsonSerializer.Deserialize<Entry[]>(bytes);
            } catch (JsonException ex) {throw new IOException("Avanzamento non valido.",ex);}
            if (parsed is null||parsed.Length>MaxRecords) throw new IOException("Avanzamento non valido.");
            var result=new Dictionary<string,Entry>(StringComparer.Ordinal);
            foreach (var e in parsed)
                if (e is null||!Supported(e.Original)||!AtOrAfter(e.Original,e.Last)||
                    e.Revision is null||!Guid.TryParseExact(e.Revision,"N",out _)||!result.TryAdd(e.Original,e))
                    throw new IOException("Avanzamento non valido.");
            return result;
        }
        private bool Exists(string original)=>Saved.Read().Contains(original,StringComparer.Ordinal);
        internal Entry? Get(string original) => Supported(original)&&Exists(original)&&
            ReadAll().TryGetValue(original,out var entry)?entry:null;
        private FileStream Lock()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(pointPath)!);
            // FileShare.None binds each read/modify/write across app processes.
            // Contention or storage failure is a refusal, not an unsafe retry.
            return new FileStream(pointPath+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        }
        private void Write(Dictionary<string,Entry> values)
        {
            if(values.Count>MaxRecords)throw new IOException("Avanzamento pieno.");
            var bytes=JsonSerializer.SerializeToUtf8Bytes(values.Values.OrderBy(e=>e.Original,StringComparer.Ordinal));
            if(bytes.Length>MaxBytes)throw new IOException("Avanzamento pieno.");
            string temporary=pointPath+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {File.WriteAllBytes(temporary,bytes);File.Move(temporary,pointPath,overwrite:true);}
            finally {if(File.Exists(temporary))File.Delete(temporary);}
        }
        private static Entry New(string original,string last)=>new(original,last,Guid.NewGuid().ToString("N"));
        internal Entry? Enable(string original)
        {
            if(!Supported(original))return null;
            using var hold=Lock();
            if(!Exists(original))return null;
            var values=ReadAll();
            if(values.TryGetValue(original,out var existing))return existing;
            var enabled=New(original,original);values[original]=enabled;Write(values);return enabled;
        }
        internal Entry? Reset(string original)
        {
            using var hold=Lock();
            var values=ReadAll();
            if(!Exists(original)||!values.ContainsKey(original))return null;
            var reset=New(original,original);values[original]=reset;Write(values);return reset;
        }
        internal void Disable(string original)
        {
            if(!Supported(original))return;
            using var hold=Lock();
            var values=ReadAll();
            if(values.Remove(original))Write(values);
        }
        internal Entry? Advance(Entry expected,string next)
        {
            using var hold=Lock();
            if(!Exists(expected.Original)||!Next(expected.Last,next))return null;
            var values=ReadAll();
            if(!values.TryGetValue(expected.Original,out var current)||current!=expected)return null;
            var advanced=New(expected.Original,next);values[expected.Original]=advanced;
            Write(values);return advanced;
        }
        // An exact saved chapter wins; only a single opted-in same-series
        // anchor can otherwise be offered for manual management.
        internal string? AnchorFor(string current)
        {
            var pages=Saved.Read();
            if(pages.Contains(current,StringComparer.Ordinal))return current;
            var matches=ReadAll().Values.Where(e=>pages.Contains(e.Original,StringComparer.Ordinal)&&
                SameSeries(e.Original,current)).Take(2).ToArray();
            return matches.Length==1?matches[0].Original:null;
        }
    }

    // One foreground, owner-chosen reading lease. Main-frame NavigationStarting,
    // a matching single document GET request, and exact full commit are required.
    // A same-target child navigation or second/mismatched method is ambiguous and
    // permanently revokes this lease. No page content, cookies, or body access.
    internal sealed class Session(Store store,Entry entry)
    {
        private Entry _entry=entry;
        private string? _committed;
        private sealed record Pending(ulong Id,string Target,bool Initial);
        private Pending? _pending;
        private int _gets;
        private bool _content, _dom;
        private bool _revoked;
        internal string First=>_entry.Last;
        internal string Original=>_entry.Original;
        private bool Current()
        {
            if(_revoked)return false;
            try {if(store.Get(_entry.Original)==_entry)return true;}catch(IOException){}catch(UnauthorizedAccessException){}
            Revoke();return false;
        }
        internal void Revoke(){_revoked=true;_committed=null;_pending=null;_gets=0;_content=_dom=false;}
        internal bool AttachExplicitCurrent(string actual,bool ownerVerifiedFull)
        {
            if(!ownerVerifiedFull||actual!=_entry.Last||!Current()||_committed is not null||_pending is not null)return false;
            _committed=actual;return true;
        }
        internal bool Begin(ulong id,string? from,string to,bool userInitiated,bool redirected,bool newDocument,bool visible)
        {
            if(!Current()||_pending is not null||redirected||!newDocument||!visible){Revoke();return false;}
            bool initial=_committed is null;
            if(initial?to!=_entry.Last:
                !userInitiated||from!=_committed||!Next(_committed!,to)){Revoke();return false;}
            _pending=new(id,to,initial);_gets=0;_content=_dom=false;return true;
        }
        internal void Child(string uri)
        {
            if(_pending is {} p&&p.Target==uri)Revoke();
        }
        internal void DocumentRequest(string uri,string method,bool documentSource)
        {
            if(_pending is not {} p||p.Target!=uri)return;
            if(!documentSource||method!="GET"||++_gets!=1)Revoke();
        }
        internal void Content(ulong id,string actual,bool errorPage)
        {
            if(_pending is {} p&&p.Id==id&&p.Target==actual) {
                _content=!errorPage;_dom=false;
                if(errorPage)Revoke();
            }
        }
        internal void Dom(ulong id,string actual)
        {
            if(_pending is {} p&&p.Id==id&&p.Target==actual&&_content)_dom=true;
        }
        internal bool Complete(ulong id,string actual,bool fullVerified,bool visible)
        {
            if(_pending is not {} p||p.Id!=id)return false;
            if(!Current()||!visible||!fullVerified||actual!=p.Target||_gets!=1||!_content||!_dom){Revoke();return false;}
            _pending=null;_gets=0;_content=_dom=false;
            if(!p.Initial) {
                try {
                    if(store.Advance(_entry,actual) is not {} next){Revoke();return false;}
                    _entry=next;
                }catch(IOException){Revoke();return false;}catch(UnauthorizedAccessException){Revoke();return false;}
            }
            _committed=actual;
            return true;
        }
    }
}
