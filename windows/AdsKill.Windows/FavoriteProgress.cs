using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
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

    // A renderer path alone may only nominate the immediately following
    // whole chapter from the exact committed bare chapter; no split/jump
    // exceptions here. A later real document receipt is still mandatory.
    internal static bool NextWholeChapterRoute(string from,string to) {
        var a=Parse(from);var b=Parse(to);
        return Same(a,b)&&a!.Part==0&&b!.Part==0&&b.Chapter==a.Chapter+1;
    }

    internal sealed record Entry(string Original,string Last,string Revision,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] bool Manual=false);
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
        private static Entry New(string original,string last,bool manual=false)=>new(original,last,Guid.NewGuid().ToString("N"),manual);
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
        internal Entry? Advance(Entry expected,string next)=>Update(expected,next,false);
        // Explicit local address marker only; no document receipt is inferred.
        internal Entry? MarkAddress(Entry expected,string next)=>Update(expected,next,true);
        private Entry? Update(Entry expected,string next,bool manual)
        {
            using var hold=Lock();
            if(!Exists(expected.Original)||!(manual?NextWholeChapterRoute(expected.Last,next):Next(expected.Last,next)))return null;
            var values=ReadAll();
            if(!values.TryGetValue(expected.Original,out var current)||current!=expected)return null;
            var advanced=New(expected.Original,next,manual);values[expected.Original]=advanced;
            Write(values);return advanced;
        }
        // Expose the distinction between no matching grant and an ambiguous
        // series. Keep the existing authority/selection policy untouched.
        internal enum AnchorKind { None, Exact, UniqueRelated, Ambiguous }
        internal sealed record AnchorMatch(AnchorKind Kind,string? Original);
        internal AnchorMatch ResolveAnchor(string current)
        {
            var pages=Saved.Read();
            if(pages.Contains(current,StringComparer.Ordinal))return new(AnchorKind.Exact,current);
            var matches=ReadAll().Values.Where(e=>pages.Contains(e.Original,StringComparer.Ordinal)&&
                SameSeries(e.Original,current)).Take(2).ToArray();
            return matches.Length switch {
                1=>new(AnchorKind.UniqueRelated,matches[0].Original),
                2=>new(AnchorKind.Ambiguous,null),
                _=>new(AnchorKind.None,null)
            };
        }
        // Existing callers retain the same exact/unique-or-none semantics.
        internal string? AnchorFor(string current)=>ResolveAnchor(current).Original;
    }

    // Per-tab, volatile diagnostic evidence. Only fixed enum values and bounded
    // counters are retained; no address, method string, content, identifiers,
    // timestamp, account, log file, network telemetry or clipboard transfer.
    internal enum Stage {
        AttachRequested, ResumeRequested, Attached, InitialBegin, NextBegin,
        MatchingGet, Content, Dom, InitialComplete, Advanced,
        ConsentChanged, StorageUnavailable, AttachNotFull, AttachMismatch,
        NotCurrent, PendingNavigation, Redirect, NotNewDocument, Hidden,
        InitialMismatch, NoUserGesture, SourceMismatch, NotNext,
        DeniedReported, DeniedBackground, NativeNavigation, SameDocumentRoute,
        SameDocumentFragment, SameDocumentQuery, SameDocumentPath, SameDocumentOrigin, SameDocumentOther,
        SameDocumentPathCandidate, SameDocumentPathExpired, OwnerVerificationRequested, CandidateFullAwaitingOwner, OwnerVerificationExpired, OwnerMarkedAddress,
        RequestEventUnavailable, ChildMatches, WrongRequestSource, WrongMethod,
        DuplicateGet, NoMatchingGet, ErrorPage, MissingContent, MissingDom,
        NotFull, ActualMismatch, CompletionNotBound, AdvanceRefused
    }
    internal sealed class Diagnostic {
        private readonly Queue<Stage> _events=new();
        private const int Limit=24;
        internal Stage? Reason {get;private set;}
        internal void Start(Stage stage){_events.Clear();Reason=null;Note(stage);}
        internal void Note(Stage stage){
            if(_events.Count==Limit)_events.Dequeue();
            _events.Enqueue(stage);
        }
        internal void Reject(Stage stage){if(Reason is null){Reason=stage;Note(stage);}}
        internal string Summary()=>_events.Count==0?"Nessun tentativo in questa scheda.":
            "Motivo: "+(Reason?.ToString()??"nessun rifiuto")+"\r\nEventi (ultimi 24): "+string.Join(" → ",_events);
    }

    // One foreground, owner-chosen reading lease. Main-frame NavigationStarting,
    // a matching single document GET request, and exact full commit are required.
    // A same-target child navigation or second/mismatched method is ambiguous and
    // permanently revokes this lease. No page content, cookies, or body access.
    internal sealed class Session(Store store,Entry entry,Diagnostic? diagnostic=null)
    {
        private Entry _entry=entry;
        private string? _committed;
        private string? _fragmentSource;
        private const long RouteWindowMs=60000, OwnerWindowMs=5000;
        private sealed record RouteCandidate(string Target,long Deadline);
        private RouteCandidate? _routeCandidate;
        private long? _ownerUntil;
        private sealed record Pending(ulong Id,string Target,bool Initial,RouteCandidate? Candidate=null,bool VerifyOwner=false);
        private Pending? _pending;
        private int _gets;
        private bool _content, _dom;
        private bool _revoked;
        internal string First=>_entry.Last;
        internal string Original=>_entry.Original;
        internal bool HasFragmentProof=>_fragmentSource is not null;
        internal bool HasRouteCandidate=>_routeCandidate is not null;
        internal bool HasRouteVerification=>HasRouteCandidate||_pending?.Candidate is not null;
        private bool Current()
        {
            if(_revoked)return false;
            try {if(store.Get(_entry.Original)==_entry)return true;}
            catch(IOException){Revoke(Stage.StorageUnavailable);return false;}
            catch(UnauthorizedAccessException){Revoke(Stage.StorageUnavailable);return false;}
            Revoke(Stage.ConsentChanged);return false;
        }
        internal void Revoke(Stage reason=Stage.NativeNavigation){
            if(!_revoked)diagnostic?.Reject(reason);
            _revoked=true;_committed=null;_fragmentSource=null;_routeCandidate=null;_ownerUntil=null;_pending=null;_gets=0;_content=_dom=false;
        }
        private bool Refuse(Stage reason){Revoke(reason);return false;}
        internal bool AttachExplicitCurrent(string actual,bool ownerVerifiedFull)
        {
            if(!ownerVerifiedFull){diagnostic?.Reject(Stage.AttachNotFull);return false;}
            if(actual!=_entry.Last||_committed is not null||_pending is not null){diagnostic?.Reject(Stage.AttachMismatch);return false;}
            if(!Current())return false;
            _committed=actual;diagnostic?.Note(Stage.Attached);return true;
        }
        // Only a native non-new-document SourceChanged can supply this
        // narrow local lease continuation. The exact bare committed chapter
        // remains the sole progress point. A hash is never a bookmark, new
        // document receipt, external proposal or audit/consent authority.
        private static Stage Route(string committed,string actual)
        {
            if(actual.Length>4096||actual.Any(c=>char.IsControl(c)||c=='\\')||
                !Uri.TryCreate(committed,UriKind.Absolute,out var original)||
                !Uri.TryCreate(actual,UriKind.Absolute,out var current))return Stage.SameDocumentOther;
            if(!string.Equals(original.Scheme,current.Scheme,StringComparison.Ordinal)||
                original.IdnHost!=current.IdnHost||original.Port!=current.Port||
                current.UserInfo.Length!=0)return Stage.SameDocumentOrigin;
            if(original.AbsolutePath!=current.AbsolutePath)return Stage.SameDocumentPath;
            int hash=actual.IndexOf('#');
            string bare=hash<0?actual:actual[..hash];
            if(current.Query!=original.Query||bare.Contains('?'))return Stage.SameDocumentQuery;
            if(bare!=committed||current.GetLeftPart(UriPartial.Path)!=committed)return Stage.SameDocumentOther;
            return Stage.SameDocumentFragment;
        }
        internal bool ObserveSameDocument(string? fullDocument,string displayed,string actual,bool visible,long? nowMs=null)
        {
            if(!Current())return false;
            if(_pending is not null)return Refuse(Stage.PendingNavigation);
            if(!visible)return Refuse(Stage.Hidden);
            long now=nowMs??Environment.TickCount64;
            if(_routeCandidate is {} already) {
                if(now>already.Deadline)return Refuse(Stage.SameDocumentPathExpired);
                return (fullDocument is null||fullDocument==already.Target)&&displayed==already.Target&&actual==already.Target
                    ?true:Refuse(Stage.SameDocumentPath);
            }
            if(_committed is null||displayed!=_committed||
                (fullDocument!=_committed&&!(fullDocument is null&&_fragmentSource is not null)))
                return Refuse(Stage.SourceMismatch);
            var route=Route(_committed,actual);
            if(route==Stage.SameDocumentPath&&fullDocument==_committed&&_fragmentSource is null&&
                NextWholeChapterRoute(_committed,actual)) {
                // Inert, short-lived candidate only. No write, no new
                // document/gesture authority, no automatic network request.
                _routeCandidate=new(actual,now+RouteWindowMs);
                diagnostic?.Note(Stage.SameDocumentPathCandidate);
                return true;
            }
            if(route!=Stage.SameDocumentFragment)return Refuse(route);
            // Returning from a previously observed fragment to the bare URL
            // also preserves only this local lease, never the full receipt.
            if(actual==_committed&&_fragmentSource is null)return Refuse(Stage.SameDocumentOther);
            _fragmentSource=actual;
            diagnostic?.Note(Stage.SameDocumentFragment);
            return true;
        }
        internal string? SourceForNext(string? fullDocument,string displayed,string actual,long? nowMs=null)
        {
            if(_routeCandidate is {} route)
                return (fullDocument is null||fullDocument==route.Target)&&displayed==route.Target&&actual==route.Target&&
                    (nowMs??Environment.TickCount64)<=route.Deadline?_committed:null;
            if(fullDocument is not null&&fullDocument==displayed&&fullDocument==actual)return fullDocument;
            return fullDocument is null&&_fragmentSource is not null&&_fragmentSource==actual&&
                displayed==_committed?_committed:null;
        }
        internal bool CanVerifyRoute(string displayed,string actual,bool visible,long? nowMs=null)
        {
            if(_routeCandidate is not {} route||!Current())return false;
            if((nowMs??Environment.TickCount64)>route.Deadline)return Refuse(Stage.SameDocumentPathExpired);
            if(!visible)return Refuse(Stage.Hidden);
            if(displayed!=route.Target||actual!=route.Target)return Refuse(Stage.SourceMismatch);
            return _ownerUntil is null&&_pending is null;
        }
        // Only the native chrome button supplies this one-use authorization.
        // Renderer gesture flags are deliberately NOT accepted: a timer
        // following a legitimate page click can inherit IsUserInitiated.
        internal bool AuthorizeRouteVerification(string displayed,string actual,bool visible,long? nowMs=null)
        {
            long now=nowMs??Environment.TickCount64;
            if(!CanVerifyRoute(displayed,actual,visible,now))return false;
            _ownerUntil=now+OwnerWindowMs;
            diagnostic?.Note(Stage.OwnerVerificationRequested);
            return true;
        }
        internal bool Begin(ulong id,string? from,string to,bool userInitiated,bool redirected,bool newDocument,bool visible,
            bool nativeReload=false,long? nowMs=null)
        {
            if(!Current())return false;
            if(redirected)return Refuse(Stage.Redirect);
            if(_pending is not null)return Refuse(Stage.PendingNavigation);
            var candidate=_routeCandidate;
            if(candidate is null&&!newDocument)return Refuse(Stage.NotNewDocument);
            if(!visible)return Refuse(Stage.Hidden);
            if(candidate is not null) {
                long now=nowMs??Environment.TickCount64;
                if(now>candidate.Deadline)return Refuse(Stage.SameDocumentPathExpired);
                if(!newDocument&&!nativeReload)return Refuse(Stage.NotNewDocument);
                if(to!=candidate.Target)return Refuse(Stage.NotNext);
                if(from!=_committed)return Refuse(Stage.SourceMismatch);
                bool owner=_ownerUntil is not null;
                if(owner&&(now>_ownerUntil!.Value||!nativeReload))
                    return Refuse(Stage.OwnerVerificationExpired);
                _routeCandidate=null;_ownerUntil=null;_fragmentSource=null;
                _pending=new(id,to,false,candidate,owner);_gets=0;_content=_dom=false;
                diagnostic?.Note(Stage.NextBegin);return true;
            }
            bool initial=_committed is null;
            if(initial) {
                if(to!=_entry.Last)return Refuse(Stage.InitialMismatch);
            } else {
                if(!userInitiated)return Refuse(Stage.NoUserGesture);
                if(from!=_committed)return Refuse(Stage.SourceMismatch);
                if(!Next(_committed!,to))return Refuse(Stage.NotNext);
            }
            _fragmentSource=null;
            _pending=new(id,to,initial);_gets=0;_content=_dom=false;
            diagnostic?.Note(initial?Stage.InitialBegin:Stage.NextBegin);return true;
        }
        internal void Child(string uri)
        {
            if(_pending is {} p&&p.Target==uri)Revoke(Stage.ChildMatches);
        }
        internal void DocumentRequest(string uri,string method,bool documentSource)
        {
            if(_pending is not {} p||p.Target!=uri)return;
            if(!documentSource){Revoke(Stage.WrongRequestSource);return;}
            if(method!="GET"){Revoke(Stage.WrongMethod);return;}
            if(++_gets!=1){Revoke(Stage.DuplicateGet);return;}
            diagnostic?.Note(Stage.MatchingGet);
        }
        internal void Content(ulong id,string actual,bool errorPage)
        {
            if(_pending is {} p&&p.Id==id&&p.Target==actual) {
                _content=!errorPage;_dom=false;
                if(errorPage)Revoke(Stage.ErrorPage);else diagnostic?.Note(Stage.Content);
            }
        }
        internal void Dom(ulong id,string actual)
        {
            if(_pending is {} p&&p.Id==id&&p.Target==actual&&_content){_dom=true;diagnostic?.Note(Stage.Dom);}
        }
        internal bool Complete(ulong id,string actual,bool fullVerified,bool visible,long? nowMs=null)
        {
            if(_pending is not {} p||p.Id!=id){if(!_revoked)diagnostic?.Note(Stage.CompletionNotBound);return false;}
            if(!Current())return false;
            if(!visible)return Refuse(Stage.Hidden);
            if(!fullVerified)return Refuse(Stage.NotFull);
            if(actual!=p.Target)return Refuse(Stage.ActualMismatch);
            if(_gets!=1)return Refuse(Stage.NoMatchingGet);
            if(!_content)return Refuse(Stage.MissingContent);
            if(!_dom)return Refuse(Stage.MissingDom);
            _pending=null;_gets=0;_content=_dom=false;
            if(p.Candidate is {} candidate) {
                if((nowMs??Environment.TickCount64)>candidate.Deadline)return Refuse(Stage.SameDocumentPathExpired);
                if(!p.VerifyOwner) {
                    _routeCandidate=candidate;
                    diagnostic?.Note(Stage.CandidateFullAwaitingOwner);return true;
                }
            }
            if(!p.Initial) {
                try {
                    if(store.Advance(_entry,actual) is not {} next)return Refuse(Stage.AdvanceRefused);
                    _entry=next;
                }catch(IOException){return Refuse(Stage.StorageUnavailable);}
                catch(UnauthorizedAccessException){return Refuse(Stage.StorageUnavailable);}
            }
            _committed=actual;
            diagnostic?.Note(p.Initial?Stage.InitialComplete:Stage.Advanced);
            return true;
        }
    }
}

// Native chrome eligibility for an explicitly saved *address*, not a page
// receipt. Only successful normal completion (including exact known history)
// may nominate an address. Failed/partial/error/renderer-only routes never
// nominate one. This object cannot authorize navigation or audit access.
internal sealed record ManualChapterDocument(ulong NavigationId,string Address)
{
    private static bool ExactApproved(string? page,string? origin)=>
        page is not null&&origin is not null&&FavoriteProgress.Supported(page)&&
        BrowserAddress.TryAddress(page,out var uri)&&uri!.AbsoluteUri==page&&BrowserAddress.Origin(uri)==origin;
    internal static ManualChapterDocument? Capture(ulong id,string actual,string? origin,bool succeeded,
        BrowserNormalDocument.Evidence evidence,bool errorPage=false)=>
        succeeded&&!errorPage&&(evidence is BrowserNormalDocument.Evidence.FullHttp or BrowserNormalDocument.Evidence.KnownHistory)&&
        ExactApproved(actual,origin)?new(id,actual):null;
    internal bool Current(ulong? id,string displayed,string actual,string? origin,bool visible,bool ordinary)=>
        visible&&ordinary&&id==NavigationId&&displayed==Address&&actual==Address&&ExactApproved(actual,origin);
}

