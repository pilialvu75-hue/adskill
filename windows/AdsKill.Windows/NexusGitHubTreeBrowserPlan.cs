using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AdsKill.Windows;

// Pure contract for a FUTURE browser inventory adapter. No WebView creation,
// HTTP, DOM, UI, clipboard or direct-transport bridge here. The native adapter
// must share the existing exclusive public-profile/read lease with file audit,
// use the same OS-routed WebView2 environment and fixed fresh InPrivate profile,
// and keep that lease until each actual native operation/controller settles.
// This object does not itself attest that the caller's native receipt is genuine.
// Local address suggestion only; it proves neither repository visibility nor
// authority. Inspect the literal browser-owned completed address, not the DOM
// or a normalized user input. The metadata/consent gates remain independent.
internal sealed record NexusInventoryHint(string Repository,string Commit,string Page,ulong NavigationId) {
    private static readonly Regex ExactPage=new(
        @"\Ahttps://github\.com/(?<owner>[A-Za-z0-9][A-Za-z0-9-]{0,38})/(?<repo>[A-Za-z0-9][A-Za-z0-9._-]{0,99})/(?:tree|commit)/(?<sha>[A-Fa-f0-9]{40})\z",
        RegexOptions.CultureInvariant);
    internal static NexusInventoryHint? FromVisible(string? current,string? completed,string? shown,
        ulong? navigationId,bool normalApproved,bool redirected) {
        if(!normalApproved||redirected||navigationId is null||current is null||
            !string.Equals(current,completed,StringComparison.Ordinal)||
            !string.Equals(current,shown,StringComparison.Ordinal))return null;
        var match=ExactPage.Match(current);
        if(!match.Success)return null;
        var repository=match.Groups["owner"].Value+"/"+match.Groups["repo"].Value;
        return NexusGroup.RepositoryValid(repository)
            ?new(repository,match.Groups["sha"].Value.ToLowerInvariant(),current,navigationId.Value):null;
    }
}

// UI-only finite observation. This object cannot authorize, cancel, release,
// open or attach a native document. It stores one enum receipt and monotonic
// start for display; no URL, header values, body or exception text.
internal sealed class NexusInventoryObservation {
    internal enum Stage { PlanStarted, RequestAdmitted, ResponseObserved, NavigationCompletedObserved,
        ContentOpenStarted, ContentOpenReturned, BodyReadStarted, BodyReadReturned,
        StreamDisposeStarted, StreamDisposeReturned, WaitCancelledObserved, CancellationObserved,
        DeadlineObserved, PhysicalReadPending, CloseStarted, CloseStartedInCallback, CloseReturned }
    internal sealed record Progress(NexusGitHubTreeBrowserPlan.Phase Phase,Stage Stage);
    private long? _startedAt;
    private Progress? _last;
    private bool _finished,_deadlineObserved;
    internal string? Observe(Progress progress,long now) {
        if(_finished)return null;
        if(progress.Stage==Stage.PlanStarted) {
            if(_startedAt is not null)return null; // never restart the observation budget
            _startedAt=now;
        }
        if(_startedAt is null)return null;
        _last=progress;
        if(progress.Stage==Stage.DeadlineObserved)_deadlineObserved=true;
        return Code(now);
    }
    private bool Pending(long now)=>_deadlineObserved||
        (_startedAt is long started&&now>=started&&now-started>=NexusGitHubTreeIndex.Deadline.TotalMilliseconds);
    private string? Code(long now)=>_finished||_last is not { } last?null:
        (Pending(now)?"Pending_":"")+"Progress_"+last.Phase+"_"+last.Stage;
    internal string? PendingReceipt(long now)=>Pending(now)?Code(now):null;
    internal void Finish(){_finished=true;}
}

internal sealed class NexusGitHubTreeBrowserPlan : IDisposable
{
    internal enum Phase { Metadata, Commit, Tree }
    internal sealed record Scope(string Repository,string Commit,bool ExplicitBrowserLookup,
        bool Tor,bool PrivateContext,CancellationToken Revoked,Func<bool> Current);
    internal sealed record Document(Phase Phase,string ApiUrl,int MaxBytes);
    internal sealed record Response(Document Document,int DeclaredBytes);
    private static readonly UTF8Encoding StrictUtf8=new(false,true);
    private static readonly Regex ShaPattern=new(@"\A[a-f0-9]{40}\z",RegexOptions.CultureInvariant);
    private const string Prefix="https://api.github.com/repos/";
    private readonly Scope _scope;
    private readonly CancellationTokenSource _deadline;
    private readonly CancellationToken _cancellation;
    private readonly int _ownerThreadId=Environment.CurrentManagedThreadId;
    private int _invalidThreadOrReentry;
    private bool _inTransition;
    private string _repository;
    private string? _treeSha;
    private Phase _phase=Phase.Metadata;
    private Document? _active;
    private object? _identity;
    private ulong? _navigation;
    private bool _requestSeen,_navigationComplete,_accepted,_failed,_complete,_disposed,_taken;
    private Response? _response;
    private JsonDocument? _body;
    private NexusGitHubTreeIndex.Index? _inventory;

    private NexusGitHubTreeBrowserPlan(Scope scope,CancellationToken ownerCancel) {
        _scope=scope;_repository=scope.Repository;
        _deadline=CancellationTokenSource.CreateLinkedTokenSource(scope.Revoked,ownerCancel);
        _cancellation=_deadline.Token;
        _deadline.CancelAfter(NexusGitHubTreeIndex.Deadline);
    }
    private static bool Sha(string? sha)=>sha is not null && ShaPattern.IsMatch(sha);
    private static bool Allowed(Scope scope) {
        if (!scope.ExplicitBrowserLookup||scope.Tor||scope.PrivateContext||
            !scope.Revoked.CanBeCanceled||scope.Revoked.IsCancellationRequested||
            !NexusGroup.RepositoryValid(scope.Repository)||!Sha(scope.Commit)) return false;
        try{return scope.Current();}catch{return false;}
    }
    internal static NexusGitHubTreeBrowserPlan? Start(Scope scope,CancellationToken ownerCancel=default)=>
        Allowed(scope)&&!ownerCancel.IsCancellationRequested?new(scope,ownerCancel):null;
    // The immutable token alone is safe to observe off-thread. The native
    // adapter MUST marshal every state transition to the creating UI STA,
    // including the completed off-STA read and real native settlement.
    internal CancellationToken Cancellation=>_cancellation;
    private readonly struct Transition(NexusGitHubTreeBrowserPlan owner):IDisposable {
        public void Dispose()=>owner._inTransition=false;
    }
    private Transition Enter() {
        // Never mutate/dispose owner state from a foreign thread. A misuse
        // invalidates future owner authority; the adapter must abort/close
        // and await native settlement on the owner thread, not release a
        // global lease from this exception.
        if(Environment.CurrentManagedThreadId!=_ownerThreadId||_inTransition) {
            Interlocked.Exchange(ref _invalidThreadOrReentry,1);
            throw new InvalidOperationException("Inventory transition requires its non-reentrant owner thread.");
        }
        _inTransition=true;
        return new(this);
    }
    private bool Current()=>!_failed&&!_disposed&&!_cancellation.IsCancellationRequested&&
        Volatile.Read(ref _invalidThreadOrReentry)==0&&Allowed(_scope)&&
        Volatile.Read(ref _invalidThreadOrReentry)==0&&!_cancellation.IsCancellationRequested;
    private void Check() {if(!Current())throw new OperationCanceledException();}
    internal void Abort() {
        using var transition=Enter();
        AbortCore();
    }
    private void AbortCore() {
        if(_disposed)return;
        _failed=true;_inventory=null;_body?.Dispose();_body=null;
        _active=null;_identity=null;_navigation=null;_response=null;
        try{_deadline.Cancel();}catch(AggregateException){/* remain failed */}
    }
    private bool Fail(){AbortCore();return false;}
    private bool IsActive(Document document)=>Current()&&ReferenceEquals(_active,document);
    private bool SameNative(Document document,object nativeIdentity,ulong navigation,string uri)=>
        IsActive(document)&&ReferenceEquals(_identity,nativeIdentity)&&_navigation==navigation&&document.ApiUrl==uri;

    // One typed exact URL at a time; no arbitrary caller-supplied destination,
    // no default branch, body-derived link, file content or fourth request.
    internal Document? PrepareDocument() {
        using var transition=Enter();
        if(!Current()){AbortCore();return null;}
        if(_complete||_active is not null)return null;
        var root=Prefix+_repository;
        var url=_phase switch {
            Phase.Metadata=>root,
            Phase.Commit=>root+"/git/commits/"+_scope.Commit,
            Phase.Tree=>root+"/git/trees/"+_treeSha+"?recursive=1",
            _=>throw new InvalidOperationException()
        };
        return _active=new(_phase,url,_phase==Phase.Tree?
            NexusGitHubTreeIndex.MaxTreeBytes:NexusGitHubTreeIndex.MaxMetadataBytes);
    }
    // Called only for a native, approved, newly created controller's first
    // top-level navigation. Opaque native document identity and NavigationId
    // must come from the adapter, never a renderer or a URL alone.
    internal bool BindNavigation(Document document,object nativeIdentity,ulong navigation,
        string uri,bool newTopLevel,bool redirected) {
        using var transition=Enter();
        if(!IsActive(document)||nativeIdentity is null||_identity is not null||
            !newTopLevel||redirected||document.ApiUrl!=uri)return Fail();
        _identity=nativeIdentity;_navigation=navigation;return true;
    }
    internal bool AllowDocumentRequest(Document document,object nativeIdentity,ulong navigation,
        string uri,string method,bool topLevelDocument) {
        using var transition=Enter();
        if(!SameNative(document,nativeIdentity,navigation,uri)||_requestSeen||
            method!="GET"||!topLevelDocument)return Fail();
        _requestSeen=true;return true;
    }
    // The host checks singleton headers using existing native header helper.
    // No Content-Length means no native open; do not broaden to compressed or
    // chunked bodies, even if a real GitHub response then becomes unavailable.
    internal Response? AdmitResponse(Document document,object nativeIdentity,ulong navigation,
        string uri,string method,int status,bool singletonHeaders,string? contentType,
        string? length,string? encoding,bool transferEncoding) {
        using var transition=Enter();
        if(!SameNative(document,nativeIdentity,navigation,uri)||!_requestSeen||
            _response is not null||method!="GET"||status!=200||!singletonHeaders||transferEncoding||
            (!string.Equals(contentType,"application/json",StringComparison.OrdinalIgnoreCase)&&
             !string.Equals(contentType,"application/json; charset=utf-8",StringComparison.OrdinalIgnoreCase)&&
             !string.Equals(contentType,"application/vnd.github+json",StringComparison.OrdinalIgnoreCase)&&
             !string.Equals(contentType,"application/vnd.github+json; charset=utf-8",StringComparison.OrdinalIgnoreCase))||
            (encoding is not null&&!string.Equals(encoding,"identity",StringComparison.OrdinalIgnoreCase))||
            length is null||length.Length is <1 or >7||length.Any(c=>c is <'0' or >'9')||
            !int.TryParse(length,out var count)||count<1||count>document.MaxBytes) {Fail();return null;}
        return _response=new(document,count);
    }
    // The native adapter opens exactly once in WebResourceResponseReceived,
    // holds the global actual-read lease, reads declared+1 off STA and verifies
    // EOF; only then calls this with the exact bytes and same response receipt.
    // Never call from a DOM result, later click, generic response or proxy.
    internal bool AcceptBody(Response response,object nativeIdentity,ulong navigation,
        string uri,ReadOnlyMemory<byte> body,bool exactEof) {
        using var transition=Enter();
        if(!SameNative(response.Document,nativeIdentity,navigation,uri)||
            !ReferenceEquals(_response,response)||_body is not null||_accepted||
            !exactEof||body.Length!=response.DeclaredBytes)return Fail();
        try {
            var text=StrictUtf8.GetString(body.Span);
            _body=JsonDocument.Parse(text,new JsonDocumentOptions{MaxDepth=16});
            NexusGitHubTreeIndex.UniqueProperties(_body.RootElement);
            return CompleteIfReady();
        }catch{return Fail();}
    }
    internal bool NavigationCompleted(Document document,object nativeIdentity,ulong navigation,
        string uri,bool exactCompletedDocument) {
        using var transition=Enter();
        if(!SameNative(document,nativeIdentity,navigation,uri)||_navigationComplete||
            !_requestSeen||!exactCompletedDocument)return Fail();
        _navigationComplete=true;return CompleteIfReady();
    }
    private bool CompleteIfReady() {
        if(!Current())return Fail();
        if(!_navigationComplete||_body is null)return true;
        try {
            var root=_body.RootElement;
            switch(_phase) {
                case Phase.Metadata:_repository=NexusGitHubTreeIndex.ParsePublicMetadata(root,_scope.Repository);break;
                case Phase.Commit:_treeSha=NexusGitHubTreeIndex.ParseExactCommit(root,_scope.Commit);break;
                case Phase.Tree:_inventory=NexusGitHubTreeIndex.ParseTree(root,_repository,_scope.Commit,_treeSha!,Check);break;
            }
            Check();_accepted=true;_body.Dispose();_body=null;return true;
        }catch{return Fail();}
    }
    // The future native adapter MUST call only after actual GetContentAsync,
    // stream read/dispose and the previous controller disposal have settled.
    // These are host observations, not proof this pure gate can manufacture.
    // An early/uncertain report terminates the operation; no second GET.
    internal bool RetireDocument(Document document,bool controllerDisposed,bool nativeReadSettled) {
        using var transition=Enter();
        if(!IsActive(document)||!_accepted||!controllerDisposed||!nativeReadSettled)return Fail();
        _active=null;_identity=null;_navigation=null;_response=null;
        _requestSeen=false;_navigationComplete=false;_accepted=false;
        if(_phase==Phase.Tree)_complete=true;
        else _phase=_phase==Phase.Metadata?Phase.Commit:Phase.Tree;
        return true;
    }
    internal NexusGitHubTreeIndex.Index? TakeInventory() {
        using var transition=Enter();
        if(!Current()){AbortCore();return null;}
        if(!_complete||_taken)return null;
        _taken=true;var result=_inventory;_inventory=null;return result;
    }
    public void Dispose() {
        using var transition=Enter();
        if(_disposed)return;
        AbortCore();_disposed=true;_deadline.Dispose();
    }
}
