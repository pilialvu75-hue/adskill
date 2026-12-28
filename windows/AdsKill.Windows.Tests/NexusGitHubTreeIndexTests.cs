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
        var request=group.PrepareIndexedPublicFile(ticket,good.Outcome,item,true,live);
        verify(request is not null && request.Repository==Repo && request.Commit==Commit &&
            request.Path==item.Path && request.ApiUrl==Root+"/contents/"+item.Path+"?ref="+Commit &&
            group.PrepareIndexedPublicFile(ticket,good.Outcome,item,false,live) is null &&
            good.Fixture.Urls.Count==3,
            "Nexus repository selection: explicit item prepares exact existing isolated link, no GET");
        var missing=new NexusGitHubTreeIndex.Entry("not-listed.cs",Blob,1);
        verify(group.PrepareIndexedPublicFile(ticket,good.Outcome,missing,true,live) is null &&
            group.PrepareIndexedPublicFile(ticket,new(NexusGitHubTreeIndex.Stage.Timeout),item,true,live) is null &&
            group.PrepareIndexedPublicFile(ticket,good.Outcome with {Inventory=inventory with {Commit=Blob}},item,true,live) is null &&
            group.PrepareIndexedPublicFile(ticket,good.Outcome with {Inventory=inventory with {Repository="Other/Repo"}},item,true,live) is null,
            "Nexus repository selection: absent candidate, failure or wrong immutable inventory rejected");
        group.RevokeIntents(2,Repo,live);
        verify(!group.RepositoryIndexCurrent(ticket,live) &&
            group.PrepareIndexedPublicFile(ticket,good.Outcome,item,true,live) is null,
            "Nexus repository selection: revoked scope invalidates exact ticket");
        group.ReplaceIntents(2,Repo,[NexusGroup.Scope.AuditRead],live);
        verify(!group.RepositoryIndexCurrent(ticket,live),
            "Nexus repository selection: restoring permission does not revive stale ticket");
        var freshTicket=group.PrepareRepositoryIndex(1,2,Repo,Commit,true,live)!;
        group.Select([1,2,3],live);
        verify(!group.RepositoryIndexCurrent(freshTicket,live) &&
            group.PrepareIndexedPublicFile(freshTicket,good.Outcome,item,true,live) is null,
            "Nexus repository selection: changed group invalidates prepared selection");
        verify(group.ReplaceIntents(2,"Other/Repo",[NexusGroup.Scope.AuditRead],live) &&
            group.ReplaceIntents(3,Repo,[NexusGroup.Scope.AuditRead],live),
            "Nexus repository selection: alternative scopes granted before exact issuance");
        freshTicket=group.PrepareRepositoryIndex(1,2,Repo,Commit,true,live)!;
        foreach(var clone in new[]{freshTicket with {},freshTicket with {Commit=Blob},
            freshTicket with {Repository="Other/Repo"},freshTicket with {Recipient=3},
            freshTicket with {Source=3}}) {
            verify(!group.RepositoryIndexCurrent(clone,live) &&
                group.PrepareIndexedPublicFile(clone,good.Outcome,item,true,live) is null,
                "Nexus repository selection: equal or changed record clones are not issued tickets");
        }
        verify(group.RepositoryIndexCurrent(freshTicket,live),
            "Nexus repository selection: rejected clones do not invalidate issued ticket");
        var replacement=group.PrepareRepositoryIndex(1,2,Repo,Commit,true,live)!;
        verify(!group.RepositoryIndexCurrent(freshTicket,live) &&
            group.PrepareIndexedPublicFile(freshTicket,good.Outcome,item,true,live) is null &&
            group.RepositoryIndexCurrent(replacement,live),
            "Nexus repository selection: fresh issuance retires prior even identical scope");
        verify(!group.RepositoryIndexCurrent(replacement,[2,3]) &&
            !group.RepositoryIndexCurrent(replacement,live),
            "Nexus repository selection: closed source invalidates ticket without revival");
        group.Select([1,2,3],live);
        freshTicket=group.PrepareRepositoryIndex(1,2,Repo,Commit,true,live)!;
        verify(!group.RepositoryIndexCurrent(freshTicket,[1,3]) &&
            group.PrepareIndexedPublicFile(freshTicket,good.Outcome,item,true,[1,3]) is null,
            "Nexus repository selection: closed recipient invalidates prepared selection");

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
