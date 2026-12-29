using System.Text;
using System.Text.Json;
using AdsKill.Windows;
using Plan=AdsKill.Windows.NexusGitHubTreeBrowserPlan;

internal static class NexusGitHubTreeBrowserPlanTests
{
    private const string Repo="Fixture/Repo",Commit="1111111111111111111111111111111111111111",
        Tree="2222222222222222222222222222222222222222",Blob="3333333333333333333333333333333333333333";
    private const string Root="https://api.github.com/repos/"+Repo;
    private static readonly string Meta=JsonSerializer.Serialize(new{full_name=Repo,@private=false,visibility="public"});
    private static readonly string CommitJson=JsonSerializer.Serialize(new{sha=Commit,tree=new{sha=Tree}});
    private static readonly string TreeJson=JsonSerializer.Serialize(new{sha=Tree,truncated=false,
        tree=new[]{new{path="file.cs",mode="100644",type="blob",sha=Blob,size=12}}});
    private static Plan.Scope Scope(CancellationToken revoke,bool approved=true,bool tor=false,bool privateContext=false)=>
        new(Repo,Commit,approved,tor,privateContext,revoke,()=>true);
    private sealed record Native(Plan.Document Document,object Identity,ulong Id,Plan.Response Response,byte[] Bytes);
    private static Native StartDocument(Plan plan,string expected,string json,Action<bool,string> verify,ulong navId) {
        var doc=plan.PrepareDocument()!;
        verify(doc.ApiUrl==expected&&plan.PrepareDocument()==null,"Nexus browser inventory: only one exact typed document");
        var identity=new object();
        verify(plan.BindNavigation(doc,identity,navId,expected,true,false)&&
            plan.AllowDocumentRequest(doc,identity,navId,expected,"GET",true),"Nexus browser inventory: bind exact opaque native document/request");
        var bytes=Encoding.UTF8.GetBytes(json);
        var receipt=plan.AdmitResponse(doc,identity,navId,expected,"GET",200,true,"application/json",
            bytes.Length.ToString(),null,false)!;
        verify(receipt is not null&&receipt.DeclaredBytes==bytes.Length,"Nexus browser inventory: exact bounded response receipt");
        return new(doc,identity,navId,receipt,bytes);
    }
    private static bool Finish(Plan plan,Native n,bool navFirst) {
        bool Nav()=>plan.NavigationCompleted(n.Document,n.Identity,n.Id,n.Document.ApiUrl,true);
        bool Body()=>plan.AcceptBody(n.Response,n.Identity,n.Id,n.Document.ApiUrl,n.Bytes,true);
        return navFirst?Nav()&&Body():Body()&&Nav();
    }
    private static void VerifyVisibleHint(Action<bool,string> verify) {
        const string page="https://github.com/"+Repo+"/tree/"+Commit;
        const string commitPage="https://github.com/"+Repo+"/commit/"+Commit;
        NexusInventoryHint? Hint(string? url,string? completed=null,string? shown=null,
            ulong? navigation=17,bool approved=true,bool redirected=false)=>
            NexusInventoryHint.FromVisible(url,completed??url,shown??url,navigation,approved,redirected);
        verify(Hint(page)==new NexusInventoryHint(Repo,Commit,page,17) &&
            Hint(commitPage)==new NexusInventoryHint(Repo,Commit,commitPage,17),
            "Nexus inventory hint: only exact visible immutable tree or commit URL");
        var upper="https://github.com/"+Repo+"/commit/"+new string('A',40);
        verify(Hint(upper)?.Commit==new string('a',40),
            "Nexus inventory hint: full hexadecimal commit normalized");
        foreach(var invalid in new[]{page+"/",page+"?x=1",page+"#fragment",
            page.Replace("https://","http://"),page.Replace("github.com","github.com.evil"),
            page.Replace("github.com","user@github.com"),page.Replace("github.com","github.com:443"),
            page.Replace("/Fixture/","/%46ixture/"),page.Replace("/Repo/","/../Repo/"),
            page.Replace("/tree/","/blob/"),page.Replace(Commit,"main"),
            page.Replace(Commit,Commit[..39]),page.Replace(Commit,new string('g',40)),
            page.Replace("/Repo/","/bad..repo/")," "+page,page+"\n"})
            verify(Hint(invalid)==null,"Nexus inventory hint: malformed, mutable, or noncanonical address denied");
        verify(Hint(page,completed:commitPage)==null&&Hint(page,shown:commitPage)==null&&
            Hint(page,navigation:null)==null&&Hint(page,approved:false)==null&&
            Hint(page,redirected:true)==null&&Hint(page,navigation:18)!=Hint(page),
            "Nexus inventory hint: stale/native identity, reload, private or redirected context not accepted");
    }
    private static void VerifyObservation(Action<bool,string> verify) {
        var observation=new NexusInventoryObservation();
        const Plan.Phase phase=Plan.Phase.Metadata;
        string? Observe(NexusInventoryObservation.Stage stage,long now)=>observation.Observe(new(phase,stage),now);
        verify(Observe(NexusInventoryObservation.Stage.RequestAdmitted,100)==null&&
            observation.PendingReceipt(20000)==null,"Nexus observation: no invented plan or deadline");
        verify(Observe(NexusInventoryObservation.Stage.PlanStarted,1000)=="Progress_Metadata_PlanStarted"&&
            Observe(NexusInventoryObservation.Stage.PlanStarted,5000)==null&&
            Observe(NexusInventoryObservation.Stage.RequestAdmitted,5000)=="Progress_Metadata_RequestAdmitted",
            "Nexus observation: one budget starts and is never reset");
        var due=1000+(long)NexusGitHubTreeIndex.Deadline.TotalMilliseconds;
        verify(observation.PendingReceipt(due-1)==null&&
            observation.PendingReceipt(due)=="Pending_Progress_Metadata_RequestAdmitted",
            "Nexus observation: owner pending only at existing budget");
        verify(Observe(NexusInventoryObservation.Stage.CloseStartedInCallback,due+1)=="Pending_Progress_Metadata_CloseStartedInCallback"&&
            Observe(NexusInventoryObservation.Stage.CloseReturned,due+2)=="Pending_Progress_Metadata_CloseReturned",
            "Nexus observation: distinguish pending native close from returned close");
        observation.Finish();
        verify(observation.PendingReceipt(due+3)==null&&
            Observe(NexusInventoryObservation.Stage.DeadlineObserved,due+3)==null,
            "Nexus observation: completed owner cannot receive late progress");
        var deadlineObservation=new NexusInventoryObservation();
        deadlineObservation.Observe(new(phase,NexusInventoryObservation.Stage.PlanStarted),1000);
        verify(deadlineObservation.Observe(new(phase,NexusInventoryObservation.Stage.CancellationObserved),1100)=="Progress_Metadata_CancellationObserved"&&
            deadlineObservation.PendingReceipt(1100)==null&&
            deadlineObservation.Observe(new(phase,NexusInventoryObservation.Stage.DeadlineObserved),due-1)=="Pending_Progress_Metadata_DeadlineObserved",
            "Nexus observation: cancellation alone is not deadline; native elapsed observation is distinct");
    }
    internal static void Run(Action<bool,string> verify) {
        VerifyVisibleHint(verify);
        VerifyObservation(verify);
        using var owner=new CancellationTokenSource();
        foreach(var denied in new[]{Scope(owner.Token,false),Scope(owner.Token,tor:true),
            Scope(owner.Token,privateContext:true),Scope(CancellationToken.None),
            new Plan.Scope("bad/repo/uri",Commit,true,false,false,owner.Token,()=>true),
            new Plan.Scope(Repo,"main",true,false,false,owner.Token,()=>true),
            new Plan.Scope(Repo,Commit,true,false,false,owner.Token,()=>false)}) {
            verify(Plan.Start(denied)==null,"Nexus browser inventory: absent valid scoped browser consent denies");
        }
        using(var plan=Plan.Start(Scope(owner.Token))!) {
            var a=StartDocument(plan,Root,Meta,verify,1);
            verify(Finish(plan,a,false)&&plan.PrepareDocument()==null&&plan.TakeInventory()==null,
                "Nexus browser inventory: body-first completion cannot advance before native retire");
            verify(plan.RetireDocument(a.Document,true,true),"Nexus browser inventory: explicit settled previous controller");
            var b=StartDocument(plan,Root+"/git/commits/"+Commit,CommitJson,verify,2);
            verify(Finish(plan,b,true)&&plan.PrepareDocument()==null&&plan.TakeInventory()==null&&
                plan.RetireDocument(b.Document,true,true),"Nexus browser inventory: exact commit derives tree, nav-first");
            var c=StartDocument(plan,Root+"/git/trees/"+Tree+"?recursive=1",TreeJson,verify,3);
            verify(Finish(plan,c,false)&&plan.TakeInventory()==null&&plan.PrepareDocument()==null,
                "Nexus browser inventory: tree body alone cannot deliver before native retire");
            verify(plan.RetireDocument(c.Document,true,true)&&plan.PrepareDocument()==null,
                "Nexus browser inventory: no fourth document");
            var index=plan.TakeInventory();
            verify(index?.Rows==1&&index.Candidates.Single().Path=="file.cs"&&index.FilesRead==0&&
                plan.TakeInventory()==null,"Nexus browser inventory: exact final owner-only inventory, no files read");
        }
        foreach(var bad in new[]{("0",(string?)null,false),("131073",null,false),("65536","gzip",false),
            ("65536",null,true),("1,1",null,false),((string?)null,null,false)}) {
            using var plan=Plan.Start(Scope(owner.Token))!;
            var doc=plan.PrepareDocument()!;var id=new object();
            verify(plan.BindNavigation(doc,id,1,Root,true,false)&&plan.AllowDocumentRequest(doc,id,1,Root,"GET",true),
                "Nexus browser inventory: synthetic exact document prepared");
            verify(plan.AdmitResponse(doc,id,1,Root,"GET",200,true,"application/json",bad.Item1,bad.Item2,bad.Item3)==null&&
                plan.PrepareDocument()==null&&plan.TakeInventory()==null,"Nexus browser inventory: unsupported framing denies native open");
        }
        using(var plan=Plan.Start(Scope(owner.Token))!) {
            var a=StartDocument(plan,Root,Meta,verify,1);
            verify(Finish(plan,a,true)&&!plan.RetireDocument(a.Document,true,false)&&
                plan.PrepareDocument()==null&&plan.TakeInventory()==null,"Nexus browser inventory: actual native settlement required");
        }
        using(var plan=Plan.Start(Scope(owner.Token))!) {
            var a=StartDocument(plan,Root,Meta,verify,1);
            verify(!plan.AcceptBody(a.Response,new object(),a.Id,a.Document.ApiUrl,a.Bytes,true)&&
                plan.PrepareDocument()==null,"Nexus browser inventory: foreign native identity refuses");
        }
        using(var plan=Plan.Start(Scope(owner.Token))!) {
            var a=StartDocument(plan,Root,Meta,verify,1);
            verify(!plan.AcceptBody(a.Response,a.Identity,a.Id,a.Document.ApiUrl,a.Bytes,false)&&
                plan.PrepareDocument()==null,"Nexus browser inventory: missing EOF refuses");
        }
        using(var plan=Plan.Start(Scope(owner.Token))!) {
            var a=StartDocument(plan,Root,Meta,verify,1);
            verify(!plan.NavigationCompleted(a.Document,a.Identity,2,a.Document.ApiUrl,true)&&
                plan.PrepareDocument()==null,"Nexus browser inventory: stale navigation ID refuses");
        }
        using(var plan=Plan.Start(Scope(owner.Token))!) {
            var a=StartDocument(plan,Root,Meta,verify,1);
            verify(plan.AcceptBody(a.Response,a.Identity,a.Id,a.Document.ApiUrl,a.Bytes,true)&&
                !plan.AcceptBody(a.Response,a.Identity,a.Id,a.Document.ApiUrl,a.Bytes,true)&&
                plan.PrepareDocument()==null,"Nexus browser inventory: duplicate response refuses");
        }
        using(var plan=Plan.Start(Scope(owner.Token))!) {
            var a=StartDocument(plan,Root,Meta,verify,1);
            verify(Finish(plan,a,true)&&plan.RetireDocument(a.Document,true,true),
                "Nexus browser inventory: prior exact stage retired");
            var b=StartDocument(plan,Root+"/git/commits/"+Commit,CommitJson,verify,2);
            verify(!plan.AcceptBody(a.Response,a.Identity,a.Id,a.Document.ApiUrl,a.Bytes,true)&&
                plan.PrepareDocument()==null&&plan.TakeInventory()==null,"Nexus browser inventory: old response cannot cross stages");
        }
        using(var plan=Plan.Start(Scope(owner.Token))!) {
            var a=StartDocument(plan,Root,Meta.Replace("false","true"),verify,1);
            verify(!Finish(plan,a,false)&&plan.PrepareDocument()==null,
                "Nexus browser inventory: private metadata never derives commit request");
        }
        // All mutating methods are owner-thread-only. The worker may
        // observe Cancellation, but must marshal body and retirement.
        using(var plan=Plan.Start(Scope(owner.Token))!) {
            var a=StartDocument(plan,Root,Meta,verify,1);
            var rejected=0;var unexpected=false;
            var worker=new Thread(()=>{
                Action[] operations={
                    ()=>plan.PrepareDocument(),
                    ()=>plan.BindNavigation(a.Document,a.Identity,a.Id,Root,true,false),
                    ()=>plan.AllowDocumentRequest(a.Document,a.Identity,a.Id,Root,"GET",true),
                    ()=>plan.AdmitResponse(a.Document,a.Identity,a.Id,Root,"GET",200,true,"application/json",
                        a.Bytes.Length.ToString(),null,false),
                    ()=>plan.AcceptBody(a.Response,a.Identity,a.Id,Root,a.Bytes,true),
                    ()=>plan.NavigationCompleted(a.Document,a.Identity,a.Id,Root,true),
                    ()=>plan.RetireDocument(a.Document,true,true),
                    ()=>plan.TakeInventory(),
                    ()=>plan.Abort(),()=>plan.Dispose()
                };
                foreach(var operation in operations) {
                    try{operation();unexpected=true;}
                    catch(InvalidOperationException){rejected++;}
                    catch{unexpected=true;}
                }
            });
            worker.Start();worker.Join();
            verify(!unexpected&&rejected==10&&!plan.Cancellation.IsCancellationRequested,
                "Nexus browser inventory: all foreign transitions reject without owner state disposal");
            verify(!plan.AcceptBody(a.Response,a.Identity,a.Id,Root,a.Bytes,true)&&
                plan.Cancellation.IsCancellationRequested&&plan.PrepareDocument()==null&&plan.TakeInventory()==null,
                "Nexus browser inventory: foreign attempt invalidates subsequent owner authority");
        }
        {
            Plan? plan=null;var reenter=false;var rejected=false;
            var scope=new Plan.Scope(Repo,Commit,true,false,false,owner.Token,()=>{
                if(reenter) {
                    try{plan!.PrepareDocument();}
                    catch(InvalidOperationException){rejected=true;}
                }
                return true;
            });
            using(plan=Plan.Start(scope)!) {
                reenter=true;
                verify(plan.PrepareDocument()==null&&rejected&&plan.Cancellation.IsCancellationRequested&&
                    plan.TakeInventory()==null,"Nexus browser inventory: reentrant consent callback cannot issue a document");
            }
        }
        using(var revoke=new CancellationTokenSource())
        using(var plan=Plan.Start(Scope(revoke.Token))!) {
            var a=StartDocument(plan,Root,Meta,verify,1);
            revoke.Cancel();
            verify(plan.Cancellation.IsCancellationRequested&&
                !plan.AcceptBody(a.Response,a.Identity,a.Id,a.Document.ApiUrl,a.Bytes,true)&&
                plan.PrepareDocument()==null&&plan.TakeInventory()==null,
                "Nexus browser inventory: live scope revocation cancels and refuses late delivery");
        }
    }
}
