using System.Net;
using System.Text;
using System.Text.Json;
using AdsKill.Windows;

internal static class NexusGitHubTreeIndexTests
{
    private const string Repo="Fixture/Repo";
    private const string Commit="1111111111111111111111111111111111111111";
    private const string Tree="2222222222222222222222222222222222222222";
    private const string Blob="3333333333333333333333333333333333333333";
    private const string Root="https://api.github.com/repos/"+Repo;
    private static readonly CancellationTokenSource ApprovedRevocation=new();
    private static readonly NexusGitHubTreeIndex.Consent Approved=
        new(Repo,Commit,true,false,false,ApprovedRevocation.Token,()=>true);
    private static string Metadata()=>JsonSerializer.Serialize(new {full_name=Repo,@private=false,visibility="public"});
    private static string GitCommit()=>JsonSerializer.Serialize(new {sha=Commit,tree=new {sha=Tree}});
    private static object Row(string path,string mode="100644",string type="blob",long? size=1) =>
        size.HasValue ? new {path,mode,type,sha=Blob,size=size.Value} :
            (object)new {path,mode,type,sha=Blob};
    private static string GitTree(object[] rows,bool truncated=false,string sha=Tree)=>
        JsonSerializer.Serialize(new {sha,truncated,tree=rows});
    private static HttpResponseMessage Json(string body,HttpStatusCode status=HttpStatusCode.OK)=>
        new(status) {Content=new StringContent(body,Encoding.UTF8,"application/json")};

    private sealed class Fixture(Func<int,HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> send):HttpMessageHandler
    {
        internal readonly List<string> Urls=[];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancel)
        {
            if(request.Method!=HttpMethod.Get || request.Content is not null ||
                request.Headers.Authorization is not null ||
                request.Headers.Contains("Cookie") || request.Headers.Contains("Proxy-Authorization") ||
                request.Headers.UserAgent.Count!=1 || request.Headers.Accept.Count!=1 ||
                request.Headers.AcceptEncoding.Count!=0 ||
                request.RequestUri?.Scheme!="https" || request.RequestUri.Host!="api.github.com" ||
                request.RequestUri.Port!=443 || request.RequestUri.UserInfo.Length!=0)
                throw new Exception("Fixture unauthorized transport");
            Urls.Add(request.RequestUri!.AbsoluteUri);
            return send(Urls.Count,request,cancel);
        }
    }

    private static Fixture Responses(params Func<HttpResponseMessage>[] responses)=>
        new((n,_,_)=>Task.FromResult(n<=responses.Length ? responses[n-1]() :
            throw new Exception("Unexpected GET")));

    private static async Task<(NexusGitHubTreeIndex.Outcome Outcome,Fixture Fixture)> Run(
        string metadata,string commit,string tree,NexusGitHubTreeIndex.Consent? consent=null)
    {
        var fixture=Responses(()=>Json(metadata),()=>Json(commit),()=>Json(tree));
        var index=NexusGitHubTreeIndex.CreateForTests(()=>fixture);
        return (await index.ReadAsync(Repo,Commit,consent??Approved),fixture);
    }

    internal static async Task Run(Action<bool,string> verify)
    {
        var rows=new[] {
            Row("z.cs",size:8192),Row("a.cs",mode:"100755"),Row("src","040000","tree",null),
            Row("src/b.cs",size:2),Row("src/.env"),Row("src/api_key.txt"),Row("src/credential_backup.json"),
            Row("src/id_rsa"),Row("src/ghp_abcdefghijklmnopqrstuvwxyz"),Row("src/è.cs"),
            Row("link","120000"),Row("module","160000","commit",null),
            Row("huge.cs",size:8193),Row("empty.cs",size:0),
        };
        var good=await Run(Metadata(),GitCommit(),GitTree(rows));
        var inventory=good.Outcome.Inventory;
        verify(good.Outcome.Stage==NexusGitHubTreeIndex.Stage.Complete && inventory is not null &&
            inventory.Repository==Repo && inventory.Commit==Commit && inventory.TreeSha==Tree &&
            inventory.Rows==rows.Length && inventory.Directories==1 && inventory.ExcludedType==2 &&
            inventory.ExcludedPath==6 && inventory.ExcludedSize==2 && inventory.FilesRead==0 &&
            inventory.Candidates.Select(f=>f.Path).SequenceEqual(new[]{"a.cs","src/b.cs","z.cs"}) &&
            inventory.Candidates.All(f=>f.BlobSha==Blob),
            "Nexus repository index: exact public candidate metadata, conservative exclusions and zero files read");
        verify(good.Fixture.Urls.SequenceEqual(new[]{Root,Root+"/git/commits/"+Commit,
            Root+"/git/trees/"+Tree+"?recursive=1"}),"Nexus repository index: exactly three fixed official GETs");

        // A genuine synthetic complete inventory is metadata only. Local
        // group/recipient/scope and an explicit item selection are all required
        // to prepare the existing file link, never a file read or a copy.
        var group=new NexusGroup();
        int[] live=[1,2,3];
        verify(group.Select([1,2],live),"Nexus repository selection: existing group selected");
        verify(group.PrepareRepositoryIndex(1,2,Repo,Commit,true,live) is null,
            "Nexus repository selection: no local read intent, no ticket");
        verify(group.ReplaceIntents(2,Repo,[NexusGroup.Scope.AuditRead],live),
            "Nexus repository selection: read intent established");
        verify(group.PrepareRepositoryIndex(1,2,Repo,Commit,false,live) is null &&
            group.PrepareRepositoryIndex(2,2,Repo,Commit,true,live) is null &&
            group.PrepareRepositoryIndex(1,3,Repo,Commit,true,live) is null &&
            group.PrepareRepositoryIndex(1,2,"Other/Repo",Commit,true,live) is null &&
            group.PrepareRepositoryIndex(1,2,Repo,"main",true,live) is null,
            "Nexus repository selection: exact source, recipient, repo, commit and consent required");
        var ticket=group.PrepareRepositoryIndex(1,2,Repo,Commit,true,live)!;
        var item=inventory!.Candidates[0];
        // A direct/synthetic Outcome is not a native authorization or receipt.
        verify(group.PrepareIndexedPublicFile(ticket,item,true,live) is null &&
            !group.AttachRepositoryIndex(ticket,null,live) &&
            group.PrepareIndexedFileBatchPlanSelection(ticket,item.Path,live) is null &&
            good.Fixture.Urls.Count==3,"Nexus synthetic complete metadata does not authorize file selection");
        bool forged=false;
        try { _=new NexusGitHubTreeNativeRunner.InventoryReceipt(new object(),ticket,inventory,CancellationToken.None); }
        catch(InvalidOperationException) { forged=true; }
        verify(forged,"Nexus native receipt cannot be minted by an arbitrary caller");
        NexusGitHubTreeNativeRunner.VerifyReceiptRevocationForTests(inventory,verify);
        var request=NexusGitHubFile.ParseApi(Root+"/contents/"+item.Path+"?ref="+Commit)!;
        var evidence=new NexusGitHubFile.Evidence(request,item.BlobSha,"fixture metadata only",item.Bytes);
        verify(NexusGroup.MatchesIndexedFile(inventory,evidence) &&
            !NexusGroup.MatchesIndexedFile(inventory,evidence with {BlobSha=Commit}) &&
            !NexusGroup.MatchesIndexedFile(inventory,evidence with {Bytes=item.Bytes+1}) &&
            !NexusGroup.MatchesIndexedFile(inventory,evidence with {Request=request with {Path="not-listed.cs"}}) &&
            !NexusGroup.MatchesIndexedFile(inventory,evidence with {Request=request with {Commit=Blob}}) &&
            !NexusGroup.MatchesIndexedFile(inventory,evidence with {Request=request with {Repository="Other/Repo"}}),
            "Nexus immutable metadata comparison rejects wrong path/blob/size/repo/commit; not content proof");
        group.RevokeIntents(2,Repo,live);
        verify(!group.RepositoryIndexCurrent(ticket,live) &&
            group.PrepareIndexedPublicFile(ticket,item,true,live) is null,
            "Nexus repository selection: revoked scope invalidates exact ticket");
        group.ReplaceIntents(2,Repo,[NexusGroup.Scope.AuditRead],live);
        verify(!group.RepositoryIndexCurrent(ticket,live),
            "Nexus repository selection: restoring permission does not revive stale ticket");
        var freshTicket=group.PrepareRepositoryIndex(1,2,Repo,Commit,true,live)!;
        group.Select([1,2,3],live);
        verify(!group.RepositoryIndexCurrent(freshTicket,live) &&
            group.PrepareIndexedPublicFile(freshTicket,item,true,live) is null,
            "Nexus repository selection: changed group invalidates prepared selection");
        verify(group.ReplaceIntents(2,"Other/Repo",[NexusGroup.Scope.AuditRead],live) &&
            group.ReplaceIntents(3,Repo,[NexusGroup.Scope.AuditRead],live),
            "Nexus repository selection: alternative scopes granted before exact issuance");
        freshTicket=group.PrepareRepositoryIndex(1,2,Repo,Commit,true,live)!;
        foreach(var clone in new[]{freshTicket with {},freshTicket with {Commit=Blob},
            freshTicket with {Repository="Other/Repo"},freshTicket with {Recipient=3},
            freshTicket with {Source=3}}) {
            verify(!group.RepositoryIndexCurrent(clone,live) &&
                group.PrepareIndexedPublicFile(clone,item,true,live) is null,
                "Nexus repository selection: equal or changed record clones are not issued tickets");
        }
        verify(group.RepositoryIndexCurrent(freshTicket,live),
            "Nexus repository selection: rejected clones do not invalidate issued ticket");
        var replacement=group.PrepareRepositoryIndex(1,2,Repo,Commit,true,live)!;
        verify(!group.RepositoryIndexCurrent(freshTicket,live) &&
            group.PrepareIndexedPublicFile(freshTicket,item,true,live) is null &&
            group.RepositoryIndexCurrent(replacement,live),
            "Nexus repository selection: fresh issuance retires prior even identical scope");
        verify(!group.RepositoryIndexCurrent(replacement,[2,3]) &&
            !group.RepositoryIndexCurrent(replacement,live),
            "Nexus repository selection: closed source invalidates ticket without revival");
        group.Select([1,2,3],live);
        freshTicket=group.PrepareRepositoryIndex(1,2,Repo,Commit,true,live)!;
        verify(!group.RepositoryIndexCurrent(freshTicket,[1,3]) &&
            group.PrepareIndexedPublicFile(freshTicket,item,true,[1,3]) is null,
            "Nexus repository selection: closed recipient invalidates prepared selection");

        var relabel=new NexusGroup();
        verify(relabel.Select([1,2],live)&&relabel.ReplaceIntents(2,Repo,[NexusGroup.Scope.AuditRead],live),
            "Nexus inventory relabel fixture");
        var aliasTicket=relabel.PrepareRepositoryIndex(1,2,Repo,Commit,true,live)!;
        verify(relabel.SetLabel(2,NexusGroup.Alias.Gemini,live)&&!relabel.RepositoryIndexCurrent(aliasTicket,live),
            "Nexus alias change before receipt invalidates the issued ticket");
        var customTicket=relabel.PrepareRepositoryIndex(1,2,Repo,Commit,true,live)!;
        verify(relabel.SetCustomLabel(2,"Reviewer",live)&&!relabel.RepositoryIndexCurrent(customTicket,live),
            "Nexus custom label change before receipt invalidates the issued ticket");

        foreach(var consent in new[] {
            new NexusGitHubTreeIndex.Consent(Repo,Commit,false,false,false,ApprovedRevocation.Token,()=>true),
            new NexusGitHubTreeIndex.Consent(Repo,Commit,true,true,false,ApprovedRevocation.Token,()=>true),
            new NexusGitHubTreeIndex.Consent(Repo,Commit,true,false,true,ApprovedRevocation.Token,()=>true),
            new NexusGitHubTreeIndex.Consent(Repo,Commit,true,false,false,ApprovedRevocation.Token,()=>false),
            new NexusGitHubTreeIndex.Consent(Repo,Commit,true,false,false,ApprovedRevocation.Token,()=>throw new Exception("fixture")),
            new NexusGitHubTreeIndex.Consent(Repo,Commit,true,false,false,CancellationToken.None,()=>true)
        }) {
            var denied=await Run(Metadata(),GitCommit(),GitTree(rows),consent);
            verify(denied.Outcome.Stage==NexusGitHubTreeIndex.Stage.NotAuthorized &&
                denied.Outcome.Inventory is null && denied.Fixture.Urls.Count==0,
                "Nexus repository index: absent consent/Tor/private/revoked denies before transport");
        }
        foreach(var mismatched in new[]{("Other/Repo",Commit),(Repo,Blob)}) {
            var handlers=0;
            var index=NexusGitHubTreeIndex.CreateForTests(()=>{handlers++;return Responses();});
            var result=await index.ReadAsync(mismatched.Item1,mismatched.Item2,Approved);
            verify(result.Stage==NexusGitHubTreeIndex.Stage.NotAuthorized && result.Inventory is null &&
                handlers==0,"Nexus repository index: exact consent cannot be reused for another repo or commit");
        }
        using(var alreadyRevoked=new CancellationTokenSource()) {
            alreadyRevoked.Cancel();
            var denied=await Run(Metadata(),GitCommit(),GitTree(rows),
                new(Repo,Commit,true,false,false,alreadyRevoked.Token,()=>true));
            verify(denied.Outcome.Stage==NexusGitHubTreeIndex.Stage.NotAuthorized &&
                denied.Fixture.Urls.Count==0,"Nexus repository index: pre-revoked consent denies before transport");
        }
        foreach(var invalid in new[]{("https://api.github.com/"+Repo,Commit),(Repo,"main"),(Repo,Commit.ToUpperInvariant().Replace('1','A')),("a/../b",Commit)}) {
            var calls=0;
            var index=NexusGitHubTreeIndex.CreateForTests(()=>{calls++;return Responses();});
            var result=await index.ReadAsync(invalid.Item1,invalid.Item2,Approved);
            verify(result.Stage==NexusGitHubTreeIndex.Stage.InvalidRequest && calls==0,
                "Nexus repository index: arbitrary repository URL or ref denied");
        }
        foreach(var bad in new[]{
            "{\"full_name\":\"Other/Repo\",\"private\":false,\"visibility\":\"public\"}",
            "{\"full_name\":\"Fixture/Repo\",\"private\":true,\"visibility\":\"public\"}",
            "{\"full_name\":\"Fixture/Repo\",\"private\":false,\"visibility\":\"internal\"}",
            "{\"full_name\":\"Fixture/Repo\",\"private\":false}",
            "{\"full_name\":\"Fixture/Repo\",\"private\":true,\"private\":false,\"visibility\":\"public\"}"
        }) {
            var denied=await Run(bad,GitCommit(),GitTree(rows));
            verify(denied.Outcome.Inventory is null && denied.Fixture.Urls.Count==1,
                "Nexus repository index: invalid public metadata stops before commit");
        }
        foreach(var bad in new[]{
            JsonSerializer.Serialize(new {sha=Blob,tree=new {sha=Tree}}),
            JsonSerializer.Serialize(new {sha=Commit,tree=new {sha="main"}}),
            "{\"sha\":\""+Commit+"\",\"tree\":{\"sha\":\""+Tree+"\",\"sha\":\""+Tree+"\"}}"
        }) {
            var denied=await Run(Metadata(),bad,GitTree(rows));
            verify(denied.Outcome.Inventory is null && denied.Fixture.Urls.Count==2,
                "Nexus repository index: invalid exact commit/tree identity stops before tree");
        }
        foreach(var bad in new[]{
            GitTree(rows,true),GitTree(rows,sha:Blob),GitTree([Row("a.cs"),Row("a.cs")]),
            GitTree([Row("x/../a.cs")]),GitTree([Row("/a.cs")]),GitTree([Row("a\\b.cs")]),
            GitTree([Row("a.cs",size:-1)]),GitTree([Row("a.cs","100600")]),
            GitTree([Row("a.cs","040000","blob")]),GitTree([Row("a.cs","100644","blob",null)]),
            GitTree([Row("src/a.cs")]),GitTree([Row("src"),Row("src/a.cs")]),
            GitTree([Row("src","040000","tree",1)]),GitTree([Row("src","160000","commit",1)]),
            GitTree(Enumerable.Range(0,5001).Select(i=>Row("f"+i)).ToArray()),
            "{\"sha\":\""+Tree+"\",\"truncated\":false,\"tree\":[],\"tree\":[]}"
        }) {
            var denied=await Run(Metadata(),GitCommit(),bad);
            verify(denied.Outcome.Inventory is null && denied.Fixture.Urls.Count==3,
                "Nexus repository index: malformed, duplicate, truncated or excessive tree fails closed");
        }
        var realistic=await Run(Metadata(),GitCommit(),GitTree(
            Enumerable.Range(0,2397).Select(i=>Row("f"+i+".cs")).ToArray()));
        verify(realistic.Outcome.Inventory?.Rows==2397 &&
            realistic.Outcome.Inventory.Candidates.Count==2397 && realistic.Outcome.Inventory.FilesRead==0,
            "Nexus repository index: 2397 recursive entries fit without reading files");
        var max=await Run(Metadata(),GitCommit(),GitTree(
            Enumerable.Range(0,5000).Select(i=>Row("f"+i+".cs")).ToArray()));
        verify(max.Outcome.Inventory?.Rows==5000,"Nexus repository index: exact row cap accepted");
        foreach(var status in new[]{HttpStatusCode.Forbidden,HttpStatusCode.TooManyRequests,HttpStatusCode.Redirect}) {
            var fixture=Responses(()=>new HttpResponseMessage(status) {Headers={Location=new Uri("https://example.invalid/")}});
            var result=await NexusGitHubTreeIndex.CreateForTests(()=>fixture).ReadAsync(Repo,Commit,Approved);
            verify(result.Inventory is null && fixture.Urls.Count==1 &&
                result.Stage==(status==HttpStatusCode.Redirect?NexusGitHubTreeIndex.Stage.HttpFailure:NexusGitHubTreeIndex.Stage.RateLimited),
                "Nexus repository index: 403/429/redirect stops without retry");
        }
        foreach(var response in new Func<HttpResponseMessage>[] {
            ()=>Json(new string(' ',NexusGitHubTreeIndex.MaxMetadataBytes+1)),
            ()=>new HttpResponseMessage(HttpStatusCode.OK) {
                Content=new ByteArrayContent(new byte[]{0xff,0xfe}) {Headers={ContentType=new("application/json")}}},
            ()=>new HttpResponseMessage(HttpStatusCode.OK) {
                Content=new StringContent(Metadata(),Encoding.UTF8,"text/html")},
            ()=>new HttpResponseMessage(HttpStatusCode.OK) {
                Content=new StringContent(Metadata(),Encoding.UTF8,"application/json") {Headers={ContentEncoding={"gzip"}}}},
            ()=>Json(new string('[',20)+new string(']',20))
        }) {
            var fixture=Responses(response);
            var outcome=await NexusGitHubTreeIndex.CreateForTests(()=>fixture).ReadAsync(Repo,Commit,Approved);
            verify(outcome.Inventory is null && fixture.Urls.Count==1,
                "Nexus repository index: oversized bytes, invalid UTF8/type/encoding/depth rejected");
        }
        var oversizedTree=await Run(Metadata(),GitCommit(),new string(' ',NexusGitHubTreeIndex.MaxTreeBytes+1));
        verify(oversizedTree.Outcome.Stage==NexusGitHubTreeIndex.Stage.ResponseTooLarge &&
            oversizedTree.Fixture.Urls.Count==3,"Nexus repository index: tree body cap enforced");

        bool allowed=true;
        var revoked= new Fixture((_,_,_)=>{allowed=false;return Task.FromResult(Json(Metadata()));});
        var stopped=await NexusGitHubTreeIndex.CreateForTests(()=>revoked).ReadAsync(Repo,Commit,new(Repo,Commit,true,false,false,ApprovedRevocation.Token,()=>allowed));
        verify(stopped.Stage==NexusGitHubTreeIndex.Stage.NotAuthorized && revoked.Urls.Count==1,
            "Nexus repository index: authorization revoked during first GET prevents all later GETs");

        var started=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release=new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var stalled=new Fixture((_,_,_)=>{started.TrySetResult(true);return release.Task;});
        using var cancel=new CancellationTokenSource();
        var pending=NexusGitHubTreeIndex.CreateForTests(()=>stalled).ReadAsync(Repo,Commit,Approved,cancel.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        cancel.Cancel();
        var cancelled=await pending.WaitAsync(TimeSpan.FromSeconds(2));
        var blocked=NexusGitHubTreeIndex.CreateForTests(()=>throw new Exception("Must not start a handler"));
        var busy=await blocked.ReadAsync(Repo,Commit,Approved);
        verify(cancelled.Stage==NexusGitHubTreeIndex.Stage.Cancelled && busy.Stage==NexusGitHubTreeIndex.Stage.Busy &&
            stalled.Urls.Count==1,"Nexus repository index: cancelled caller returns yet actual one-flight lease retained");
        release.SetResult(Json(Metadata()));
        // Await eventual physical completion without starting another GET.
        var after=Responses(()=>Json(Metadata()),()=>Json(GitCommit()),()=>Json(GitTree([])));
        var next=NexusGitHubTreeIndex.CreateForTests(()=>after);
        NexusGitHubTreeIndex.Outcome resumed=new(NexusGitHubTreeIndex.Stage.Busy);
        for(var i=0;i<100 && resumed.Stage==NexusGitHubTreeIndex.Stage.Busy;i++) {
            await Task.Delay(10);
            resumed=await next.ReadAsync(Repo,Commit,Approved);
        }
        verify(resumed.Stage==NexusGitHubTreeIndex.Stage.Complete && after.Urls.Count==3 &&
            stalled.Urls.Count==1,"Nexus repository index: late cancelled physical response releases lease without continuing");
        var revokeStarted=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var revokeRelease=new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var revokeStall=new Fixture((_,_,_)=>{revokeStarted.TrySetResult(true);return revokeRelease.Task;});
        using var ownerRevocation=new CancellationTokenSource();
        var scopedConsent=new NexusGitHubTreeIndex.Consent(Repo,Commit,true,false,false,ownerRevocation.Token,()=>true);
        var revoking=NexusGitHubTreeIndex.CreateForTests(()=>revokeStall).ReadAsync(Repo,Commit,scopedConsent);
        await revokeStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));
        ownerRevocation.Cancel();
        var revokedOutcome=await revoking.WaitAsync(TimeSpan.FromSeconds(2));
        var stillBusy=await blocked.ReadAsync(Repo,Commit,Approved);
        verify(revokedOutcome.Stage==NexusGitHubTreeIndex.Stage.NotAuthorized && revokedOutcome.Inventory is null &&
            stillBusy.Stage==NexusGitHubTreeIndex.Stage.Busy && revokeStall.Urls.Count==1,
            "Nexus repository index: owner revocation wakes caller while physical lease remains busy");
        revokeRelease.SetResult(Json(Metadata()));
        var recovered=Responses(()=>Json(Metadata()),()=>Json(GitCommit()),()=>Json(GitTree([])));
        var fresh=NexusGitHubTreeIndex.CreateForTests(()=>recovered);
        NexusGitHubTreeIndex.Outcome freshOutcome=new(NexusGitHubTreeIndex.Stage.Busy);
        for(var i=0;i<100 && freshOutcome.Stage==NexusGitHubTreeIndex.Stage.Busy;i++) {
            await Task.Delay(10);
            freshOutcome=await fresh.ReadAsync(Repo,Commit,Approved);
        }
        verify(freshOutcome.Stage==NexusGitHubTreeIndex.Stage.Complete && recovered.Urls.Count==3 &&
            revokeStall.Urls.Count==1,"Nexus repository index: late revoked response cannot issue subsequent GETs");
        verify(NexusGitHubTreeIndex.Deadline==TimeSpan.FromSeconds(20),"Nexus repository index: fixed whole-operation deadline");
    }
}

// This partial is compiled ONLY into the pure test executable. It exercises
// the private issuer without adding a product assembly minting test seam.
namespace AdsKill.Windows
{
    internal static partial class NexusGitHubTreeNativeRunner
    {
        private sealed class CancelOnEnumeration(int[] values,CancellationTokenSource revoke,int at) : IReadOnlyCollection<int>
        {
            internal int Enumerations;
            public int Count=>values.Length;
            public IEnumerator<int> GetEnumerator() {
                if(++Enumerations==at)revoke.Cancel();
                return ((IEnumerable<int>)values).GetEnumerator();
            }
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()=>GetEnumerator();
        }

        // Exercise the product anchor callback against a real group and the
        // existing synthetic native receipt issuer (not a product test seam).
        internal static void VerifySharedWindowForTests(NexusLocalContextArchive archive,Action<bool,string> verify) {
            var id=archive.Snapshot;
            var candidates=archive.Entries.Where(x=>x.Selected)
                .Select(x=>new NexusGitHubTreeIndex.Entry(x.Path,x.BlobSha,x.Bytes)).ToArray();
            // The archive fixture has two text files, one excluded icon and one directory.
            var index=new NexusGitHubTreeIndex.Index(id.Repository,id.Commit,id.TreeSha,candidates,4,1,0,1,0);
            var group=new NexusGroup();
            int[] live=[1,2,3];
            using var cancel=new CancellationTokenSource();
            verify(group.Select([1,2],live)&&group.ReplaceIntents(2,id.Repository,[NexusGroup.Scope.AuditRead],live),
                "Shared case: exact group and local recipient consent");
            NexusGroup.RepositoryIndexTicket Attach(int source) {
                var ticket=group.PrepareRepositoryIndex(source,2,id.Repository,id.Commit,true,live)!;
                var receipt=IssueInventoryReceipt(ticket,index,cancel.Token);
                if(receipt is null||!group.AttachRepositoryIndex(ticket,receipt,live))
                    throw new InvalidOperationException("Could not attach synthetic inventory");
                return ticket;
            }
            var original=Attach(1);
            var currentRecipient=new NexusSharedAuditRecipient(2,new object(),new object());
            NexusSharedAuditSession OpenSession(NexusGroup.RepositoryIndexTicket ticket) {
                var recipient=currentRecipient;
                NexusLocalContextArchive.Identity? Anchor() {
                    if(!recipient.Matches(currentRecipient))return null;
                    var summary=group.PrepareIndexedInventorySummary(ticket,live);
                    return summary is null?null:new(summary.Repository,summary.Commit,summary.TreeSha);
                }
                return NexusSharedAuditSession.Create(archive,true,Anchor)!;
            }
            var session=OpenSession(original);
            verify(session.TryOpen(),"Shared case: exact attached ticket opens");
            var audit=new NexusRepositoryAuditCase(session.Archive,"audit modeless",true);
            var ranges=audit.Browse("README.md");
            var first=audit.Prepare(NexusRepositoryAuditCase.Reviewer.Gemini,[ranges.Single().Id],[],true);
            verify(first is not null&&audit.Current(first),"Shared case: exact packet available while source tabs open");
            live=[1,2,3,4]; // unrelated tab opens while the shared window stays alive
            verify(session.Current()&&audit.RefreshAuthority(session.Archive,"audit modeless",true)&&audit.Current(first),
                "Shared case: an ordinary tab opening does not invalidate the current packet");
            group.Forget(1);live=[2,3,4]; // consumed inventory survives source rotation
            verify(session.Current(),"Shared case: verified local snapshot survives source tab rotation");
            verify(group.Select([2,3],live)&&group.ClearIndexedInventory(original,true,live),
                "Shared case: original exact inventory explicitly discarded");
            var replacement=Attach(3);
            verify(replacement!=null&&!ReferenceEquals(replacement,original)&&
                group.PrepareIndexedInventorySummary(replacement,live) is not null&& !session.Current(),
                "Shared case: a new exact ticket with the same identity cannot revive an old session");

            var newCase=OpenSession(replacement);
            verify(newCase.TryOpen(),"Shared case: only new consent can open replacement ticket");
            currentRecipient=currentRecipient with{OriginEpoch=new object()};
            verify(!newCase.Current(),"Shared case: recipient origin change invalidates its bound case");
            var originCase=OpenSession(replacement);
            verify(originCase.TryOpen(),"Shared case: recipient with new origin requires a new review");
            currentRecipient=currentRecipient with{Instance=new object()};
            verify(!originCase.Current(),"Shared case: replacing browser container with same serial revokes access");
            var replacementCase=OpenSession(replacement);
            verify(replacementCase.TryOpen(),"Shared case: replacement tab explicitly reviewed");
            group.Forget(2);live=[3,4];
            verify(!replacementCase.Current()&&!replacementCase.TryOpen(),"Shared case: recipient tab removal revokes access");
            verify(!session.Current()&&!newCase.Current()&&!originCase.Current(),"Shared case: revoked old cases stay revoked");
        }

        internal static void VerifyReceiptRevocationForTests(NexusGitHubTreeIndex.Index inventory,Action<bool,string> verify) {
            int[] live=[1,2];
            NexusGroup Fresh(out NexusGroup.RepositoryIndexTicket ticket) {
                var group=new NexusGroup();
                verify(group.Select(live,live)&&group.ReplaceIntents(2,inventory.Repository,[NexusGroup.Scope.AuditRead],live),
                    "Nexus receipt synthetic group scope");
                ticket=group.PrepareRepositoryIndex(1,2,inventory.Repository,inventory.Commit,true,live)!;
                verify(ticket is not null,"Nexus receipt synthetic exact ticket");
                return group;
            }
            using var revoke=new CancellationTokenSource();
            var group=Fresh(out var binding);
            var receipt=IssueInventoryReceipt(binding,inventory,revoke.Token);
            verify(receipt is not null&&group.RepositoryIndexCurrent(binding,live),"Nexus synthetic receipt initially live");
            revoke.Cancel();
            verify(group.RepositoryIndexCurrent(binding,live)&&!group.AttachRepositoryIndex(binding,receipt,live)&&
                group.RepositoryIndexCurrent(binding,live)&&receipt!.Take(binding) is null&&
                group.PrepareIndexedInventorySummary(binding,live) is null,
                "Nexus cancel after result denies attach with unchanged exact ticket and consumes capability");

            using var during=new CancellationTokenSource();
            var other=Fresh(out var otherBinding);
            var otherReceipt=IssueInventoryReceipt(otherBinding,inventory,during.Token);
            // Two participants are checked twice at the first authority check;
            // the fifth enumeration begins the second check after Take.
            var changingLive=new CancelOnEnumeration(live,during,5);
            verify(otherReceipt is not null&&!other.AttachRepositoryIndex(otherBinding,otherReceipt,changingLive)&&
                changingLive.Enumerations>=5&&during.IsCancellationRequested&&otherReceipt!.Take(otherBinding) is null&&
                other.PrepareIndexedInventorySummary(otherBinding,live) is null,
                "Nexus cancellation during final group recheck denies attachment after Take");

            using var callbackRevocation=new CancellationTokenSource();
            var scope=new NexusGitHubTreeBrowserPlan.Scope(inventory.Repository,inventory.Commit,true,false,false,
                callbackRevocation.Token,()=>{callbackRevocation.Cancel();return true;});
            verify(!ScopeStillCurrent(scope,CancellationToken.None)&&callbackRevocation.IsCancellationRequested&&
                IssueInventoryReceipt(binding,inventory,callbackRevocation.Token) is null,
                "Nexus current callback cannot cancel external token and authorize mint");

            using var planCancellation=new CancellationTokenSource();
            using var external=new CancellationTokenSource();
            var planScope=new NexusGitHubTreeBrowserPlan.Scope(inventory.Repository,inventory.Commit,true,false,false,
                external.Token,()=>{planCancellation.Cancel();return true;});
            verify(!ScopeStillCurrent(planScope,planCancellation.Token)&&planCancellation.IsCancellationRequested,
                "Nexus current callback cannot cancel active plan and authorize mint");
        }
    }
}
