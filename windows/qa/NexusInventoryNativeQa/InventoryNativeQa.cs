using Microsoft.Web.WebView2.Core;
using System.Windows.Forms;
using System.Security.Principal;
using System.Text.RegularExpressions;

namespace AdsKill.Windows;

// Disposable hosted QA only. Not referenced by or built into AdsKill.Windows.
// This is a closed TLS receipt experiment, not a production route/consent gate.
internal static class InventoryNativeQa
{
    private const string Commit="0123456789abcdef0123456789abcdef01234567";
    private const string ClosedArgs="--host-resolver-rules=\"MAP api.github.com 127.0.0.1, MAP * ~NOTFOUND\" --no-proxy-server";
    private enum QaPhase { EnvironmentGuard, IdentityGuard, EnvironmentCreate, NormalControl, Inventory, PrivateRefusal, Revocation,
        PrivateReceiptNoResult, PrivateReceiptUnsettled, PrivateReceiptRetired, PrivateReceiptPayload, PrivateReceiptExact, PrivateReceiptPhase,
        PrivateNoticeCount0, PrivateNoticeCount1, PrivateNoticeCount2, PrivateNoticeCount3, PrivateNoticeCountExtra, PrivateNoticePrefix, PrivateNoticePhase, PrivateProgress,
        PrivateNoticeFinalPreparing, PrivateNoticeFinalRequestAdmitted, PrivateNoticeFinalResponseAdmitted, PrivateNoticeFinalRetired, PrivateNoticeFinalNativeUnavailable, PrivateNoticeFinalNavigationRefused, PrivateNoticeFinalRequestRefused, PrivateNoticeFinalResponseRefused, PrivateNoticeFinalEncodedResponseRefused, PrivateNoticeFinalFramingRefused, PrivateNoticeFinalBodyRefused, PrivateNoticeFinalPayloadRefused, PrivateNoticeFinalDeadlineOrRevoked, PrivateNoticeFinalSettlementRefused }
    private static QaPhase _privateFailure=QaPhase.PrivateRefusal;
    private static void NoteFailure(QaPhase phase)=>Console.WriteLine("NEXUS_INDEX_NATIVE_FAILURE_"+phase);
    [STAThread]
    private static int Main()
    {
        if(Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true" ||
           Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT")!="github-hosted" ||
           Environment.GetEnvironmentVariable("ADS_NEXUS_INVENTORY_QA")!="closed-tls" ||
           Environment.GetEnvironmentVariable("WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS")!=ClosedArgs ||
           Environment.GetEnvironmentVariable("WEBVIEW2_USER_DATA_FOLDER") is not null ||
           Environment.GetEnvironmentVariable("WEBVIEW2_BROWSER_EXECUTABLE_FOLDER") is not null) {NoteFailure(QaPhase.EnvironmentGuard);return 2;}
        using var id=WindowsIdentity.GetCurrent();
        if(new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator)||
           !Regex.IsMatch(id.Name.Split('\\')[^1],@"\AAKWinQA[a-f0-9]{8}\z")) {NoteFailure(QaPhase.IdentityGuard);return 2;}
        ApplicationConfiguration.Initialize();
        using var form=new Form { Text="Disposable Nexus inventory QA",Width=480,Height=320 };
        var result=1;
        form.Shown+=async (_,_)=>{
            var phase=QaPhase.EnvironmentCreate;
            try {
                var folder=Path.Combine(Path.GetTempPath(),"AdsKillInventoryQA-"+Guid.NewGuid().ToString("N"));
                if(Directory.Exists(folder)) throw new InvalidOperationException();
                var env=await CoreWebView2Environment.CreateAsync(userDataFolder:folder);
                phase=QaPhase.NormalControl;
                if(!await RunNormalPositiveControl(env,form.Handle)){NoteFailure(phase);return;}
                phase=QaPhase.Inventory;
                if(!VerifyReadExact()||!await VerifyBusyFileLease(env,form.Handle)||!await Run(env,form.Handle,"fixture/inventory",true)){NoteFailure(phase);return;}
                phase=QaPhase.PrivateRefusal;
                if(!await Run(env,form.Handle,"fixture/inventory-fail",false)){NoteFailure(_privateFailure);return;}
                phase=QaPhase.Revocation;
                if(!await Run(env,form.Handle,"fixture/inventory-revoke",true,revokeAfterMetadata:true)){NoteFailure(phase);return;}
                // Last check leaves the lease intentionally poisoned for this process.
                if(!await VerifyUncertainFileBlocksInventory(env,form.Handle)||!VerifyUnsettledRetention()){NoteFailure(phase);return;}
                Console.WriteLine("NEXUS_INDEX_NATIVE_PASS");result=0;
            } catch {NoteFailure(phase);}
            finally {form.Close();}
        };
        Application.Run(form);
        return result;
    }

    // Positive control in the same disposable environment: seed and echo a
    // fixed harmless cookie in a fresh NORMAL profile, never a user's profile.
    // Only the closed fixture observes the synthetic sentinel value.
    private static async Task<bool> RunNormalPositiveControl(CoreWebView2Environment env,IntPtr parent)
    {
        const string prefix="https://api.github.com/nexus-inventory-normal-";
        var options=env.CreateCoreWebView2ControllerOptions();
        options.ProfileName="AdsKillNexusQaNormal-"+Guid.NewGuid().ToString("N");
        options.IsInPrivateModeEnabled=false;
        var controller=await env.CreateCoreWebView2ControllerAsync(parent,options);
        try {
            controller.IsVisible=false;
            var core=controller.CoreWebView2;
            if(core.Profile.IsInPrivateModeEnabled||core.Profile.ProfileName!=options.ProfileName)return false;
            core.Settings.IsScriptEnabled=false;
            core.Settings.AreHostObjectsAllowed=false;
            core.Settings.IsWebMessageEnabled=false;
            core.Settings.AreDevToolsEnabled=false;
            core.Settings.IsPasswordAutosaveEnabled=false;
            core.Settings.IsGeneralAutofillEnabled=false;
            string expected="";
            ulong? nav=null;
            bool failed=false,requestSeen=false,responseSeen=false,navigationSeen=false,echo=false;
            TaskCompletionSource<bool>? completion=null;
            void Fail(){failed=true;completion?.TrySetResult(false);}
            void Ready(){if(!failed&&responseSeen&&navigationSeen)completion?.TrySetResult(true);}
            core.BasicAuthenticationRequested+=(_,e)=>{e.Cancel=true;Fail();};
            core.ClientCertificateRequested+=(_,e)=>{e.Cancel=true;e.Handled=true;Fail();};
            core.NewWindowRequested+=(_,e)=>{e.Handled=true;Fail();};
            core.FrameNavigationStarting+=(_,e)=>{e.Cancel=true;Fail();};
            core.DownloadStarting+=(_,e)=>{e.Cancel=true;Fail();};
            core.PermissionRequested+=(_,e)=>{e.State=CoreWebView2PermissionState.Deny;Fail();};
            core.NavigationStarting+=(_,e)=>{
                if(failed||nav is not null||e.IsRedirected||e.Uri!=expected){e.Cancel=true;Fail();return;}
                nav=e.NavigationId;
            };
            core.NavigationCompleted+=(_,e)=>{
                if(failed||nav!=e.NavigationId||core.Source!=expected||!e.IsSuccess||e.HttpStatusCode!=200||navigationSeen){Fail();return;}
                navigationSeen=true;Ready();
            };
            core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All,CoreWebView2WebResourceRequestSourceKinds.All);
            core.WebResourceRequested+=(_,e)=>{
                try {
                    if(!failed&&e.Request.Uri==expected&&nav is not null&&!requestSeen&&e.Request.Method=="GET"&&
                       e.ResourceContext==CoreWebView2WebResourceContext.Document&&
                       !e.Request.Headers.Contains("Authorization")&&!e.Request.Headers.Contains("Proxy-Authorization")&&
                       (echo||!e.Request.Headers.Contains("Cookie"))){requestSeen=true;return;}
                    if(e.Request.Uri==expected)Fail();
                }catch{Fail();}
                e.Response=env.CreateWebResourceResponse(null,403,"Denied","Content-Type: text/plain\r\nCache-Control: no-store\r\n");
            };
            core.WebResourceResponseReceived+=(_,e)=>{
                try {
                    if(e.Request.Uri!=expected)return;
                    if(failed||!requestSeen||responseSeen||e.Request.Method!="GET"||e.Response.StatusCode!=200||
                       e.Request.Headers.Contains("Authorization")||e.Request.Headers.Contains("Proxy-Authorization")||
                       e.Request.Headers.Contains("Cookie")!=echo){Fail();return;}
                    responseSeen=true;Ready();
                }catch{Fail();}
            };
            foreach(var kind in new[]{"seed","echo"}) {
                if(failed)return false;
                echo=kind=="echo";expected=prefix+kind;
                nav=null;requestSeen=false;responseSeen=false;navigationSeen=false;
                completion=new(TaskCreationOptions.RunContinuationsAsynchronously);
                core.Navigate(expected);
                try {if(!await completion.Task.WaitAsync(TimeSpan.FromSeconds(10)))return false;}
                catch(TimeoutException){Fail();return false;}
            }
            return !failed;
        } finally {controller.Close();}
    }

    private sealed class OffsetZeroStream(byte[] bytes) : MemoryStream(bytes) {
        public override int Read(byte[] buffer,int offset,int count) {
            if(offset!=0)throw new NotSupportedException("Synthetic offset-zero stream.");
            return base.Read(buffer,0,Math.Min(count,17));
        }
    }

    private static bool VerifyReadExact() {
        var bytes=Enumerable.Range(0,65541).Select(i=>(byte)(i%251)).ToArray();
        using var exact=new OffsetZeroStream(bytes);
        using var shortBody=new OffsetZeroStream(bytes[..^1]);
        using var extraBody=new OffsetZeroStream(bytes);
        return NexusGitHubTreeNativeRunner.ReadExact(exact,bytes.Length,CancellationToken.None)?.SequenceEqual(bytes)==true&&
            NexusGitHubTreeNativeRunner.ReadExact(shortBody,bytes.Length,CancellationToken.None) is null&&
            NexusGitHubTreeNativeRunner.ReadExact(extraBody,bytes.Length-1,CancellationToken.None) is null;
    }

    private static async Task<bool> VerifyBusyFileLease(CoreWebView2Environment env,IntPtr parent)
    {
        using var revoke=new CancellationTokenSource();
        var scope=new NexusGitHubTreeBrowserPlan.Scope("fixture/inventory",Commit,true,false,false,revoke.Token,()=>true);
        var ticket=NexusPublicAuditLease.TryAcquireProfile();
        if(ticket is null)return false;
        try {
            var blocked=await NexusGitHubTreeNativeRunner.Run(env,parent,scope);
            if(blocked.Inventory is not null||blocked.RetiredDocuments!=0||NexusPublicAuditLease.TryAcquireProfile() is not null)return false;
        } finally {NexusPublicAuditLease.ReleaseProfile(ticket);}
        var next=NexusPublicAuditLease.TryAcquireProfile();
        if(next is null)return false;
        try {
            // The former owner's stale ticket cannot unlock the new owner.
            if(NexusPublicAuditLease.ReleaseProfile(ticket)||NexusPublicAuditLease.ReleaseProfile(new NexusPublicAuditLease.ProfileTicket())||
                NexusPublicAuditLease.TryAcquireProfile() is not null)return false;
        } finally {NexusPublicAuditLease.ReleaseProfile(next);}
        var pending=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var actual=NexusPublicAuditLease.FileRead.TryBegin(()=>pending.Task);
        if(!ReferenceEquals(actual,pending.Task))return false;
        try {
            var blocked=await NexusGitHubTreeNativeRunner.Run(env,parent,scope);
            if(blocked.Inventory is not null||blocked.RetiredDocuments!=0||!NexusPublicAuditLease.FileRead.IsBusy)return false;
            var free=NexusPublicAuditLease.TryAcquireProfile();
            if(free is null||!NexusPublicAuditLease.ReleaseProfile(free))return false;
        } finally {pending.TrySetResult(true);}
        return !NexusPublicAuditLease.FileRead.IsBusy;
    }

    private sealed class DisposeFaultStream(byte[] bytes) : MemoryStream(bytes) {
        protected override void Dispose(bool disposing) {
            base.Dispose(disposing);
            if(disposing)throw new IOException("Synthetic disposal failure.");
        }
    }

    private static async Task<bool> VerifyUncertainFileBlocksInventory(CoreWebView2Environment env,IntPtr parent) {
        // No network: invoke the same file EventCapture/ReadFlight with a
        // synthetic native stream whose disposal outcome is uncertain.
        var request=NexusGitHubFile.ParseApi("https://api.github.com/repos/fixture/inventory/contents/fixture.txt?ref="+Commit);
        if(request is null)return false;
        var stream=new DisposeFaultStream([1,2,3]);
        var file=new NexusGitHubFile.EventCapture(request,()=>true,CancellationToken.None);
        file.NavigationCompleted(request,true);
        if(!file.BeginResponse(request,3,()=>Task.FromResult<Stream>(stream),()=>true,NexusPublicAuditLease.FileRead))return false;
        var failed=await file.Completion.WaitAsync(TimeSpan.FromSeconds(5));
        if(failed.Stage!=NexusGitHubFile.ReadStage.ResponseDisposeError||failed.Json is not null||
            !NexusPublicAuditLease.FileRead.IsUncertain||!NexusPublicAuditLease.FileRead.IsBusy)return false;
        using var revoke=new CancellationTokenSource();
        var blocked=await NexusGitHubTreeNativeRunner.Run(env,parent,new("fixture/inventory",Commit,true,false,false,revoke.Token,()=>true));
        // The unchanged server receipt also fails if this ever opens a new document.
        return blocked.Settled&&blocked.Inventory is null&&blocked.RetiredDocuments==0;
    }

    private static bool VerifyUnsettledRetention()
    {
        var ticket=NexusPublicAuditLease.TryAcquireProfile();
        if(ticket is null)return false;
        NexusPublicAuditLease.ReleaseInventoryProfileIfSettled(ticket,false);
        return NexusPublicAuditLease.TryAcquireProfile() is null;
    }

    private static async Task<bool> Run(CoreWebView2Environment env,IntPtr parent,string repository,bool expected,bool revokeAfterMetadata=false)
    {
        using var revoke=new CancellationTokenSource();
        var group=new NexusGroup();int[] live=[1,2,3];
        if(!group.Select([1,2],live)||!group.ReplaceIntents(2,repository,[NexusGroup.Scope.AuditRead],live))return false;
        var binding=group.PrepareRepositoryIndex(1,2,repository,Commit,true,live);
        if(binding is null)return false;
        var notices=new List<NexusGitHubTreeNativeRunner.Notice>();
        var progress=new List<NexusInventoryObservation.Progress>();
        var settlementOrder=new List<(NexusGitHubTreeBrowserPlan.Phase Phase,bool Retired)>();
        void Notice(NexusGitHubTreeNativeRunner.Notice notice) {
            notices.Add(notice);
            if(notice.Stage==NexusGitHubTreeNativeRunner.Stage.Retired)settlementOrder.Add((notice.Phase,true));
        }
        void Progress(NexusInventoryObservation.Progress item) {
            progress.Add(item);
            if(item.Stage==NexusInventoryObservation.Stage.CloseReturned)settlementOrder.Add((item.Phase,false));
        }
        var noConsent=await NexusInventorySession.Read(env,parent,group,binding,1,false,()=>live,()=>true,revoke.Token,observer:Notice,progress:Progress);
        var denied=await NexusInventorySession.Read(env,parent,group,binding,3,true,()=>live,()=>true,revoke.Token,observer:Notice,progress:Progress);
        if(noConsent is not null||denied is not null||notices.Count!=0||progress.Count!=0||settlementOrder.Count!=0)return false;
        var result=await NexusInventorySession.Read(env,parent,group,binding,1,true,()=>live,()=>true,revoke.Token,
            count=>{
                if(NexusPublicAuditLease.TryAcquireProfile() is not null)throw new InvalidOperationException("Inventory lease lost.");
                if(revokeAfterMetadata&&count==1){group.RevokeIntents(2,repository,live);revoke.Cancel();}
            },Notice,Progress);
        if(result is null||!result.Settled) {
            if(!expected)_privateFailure=result is null?QaPhase.PrivateReceiptNoResult:QaPhase.PrivateReceiptUnsettled;
            return false;
        }
        var stages=new[]{NexusGitHubTreeNativeRunner.Stage.Preparing,NexusGitHubTreeNativeRunner.Stage.RequestAdmitted,
            NexusGitHubTreeNativeRunner.Stage.ResponseAdmitted,NexusGitHubTreeNativeRunner.Stage.Retired};
        var metadata=NexusGitHubTreeBrowserPlan.Phase.Metadata;
        if(revokeAfterMetadata)return result.RetiredDocuments==1&&result.Inventory is null&&result.Receipt is null&&result.RefusedPhase is null&&
            notices.SequenceEqual(stages.Select(stage=>new NexusGitHubTreeNativeRunner.Notice(metadata,stage)))&&
            VerifyProgress(progress,[metadata],allowCancellation:true)&&settlementOrder.SequenceEqual(new[]{(metadata,false),(metadata,true)});
        if(!expected) {
            // Keep every original strict private-refusal predicate independent
            // of the additional typed-notice assertion. Failure output is one
            // finite enum only; never raw body, headers, URL or native errors.
            if(result.RetiredDocuments!=0){_privateFailure=QaPhase.PrivateReceiptRetired;return false;}
            if(result.Inventory is not null||result.Receipt is not null){_privateFailure=QaPhase.PrivateReceiptPayload;return false;}
            if(!result.ExactReceiptsNoAdvance){_privateFailure=QaPhase.PrivateReceiptExact;return false;}
            if(result.RefusedPhase!=metadata){_privateFailure=QaPhase.PrivateReceiptPhase;return false;}
            if(notices.Count!=4) {
                _privateFailure=notices.Count switch {0=>QaPhase.PrivateNoticeCount0,1=>QaPhase.PrivateNoticeCount1,
                    2=>QaPhase.PrivateNoticeCount2,3=>QaPhase.PrivateNoticeCount3,_=>QaPhase.PrivateNoticeCountExtra};
                return false;
            }
            if(!notices.Take(3).SequenceEqual(stages.Take(3).Select(stage=>new NexusGitHubTreeNativeRunner.Notice(metadata,stage)))) {
                _privateFailure=QaPhase.PrivateNoticePrefix;return false;
            }
            if(notices[^1].Phase!=metadata){_privateFailure=QaPhase.PrivateNoticePhase;return false;}
            if(notices[^1].Stage!=NexusGitHubTreeNativeRunner.Stage.PayloadRefused) {
                _privateFailure=Enum.TryParse<QaPhase>("PrivateNoticeFinal"+notices[^1].Stage,out var typed)?typed:QaPhase.PrivateRefusal;
                return false;
            }
            if(!VerifyProgress(progress,[metadata],allowCancellation:true)||!settlementOrder.SequenceEqual(new[]{(metadata,false)})){
                _privateFailure=QaPhase.PrivateProgress;return false;
            }
            return true;
        }
        var phases=new[]{metadata,NexusGitHubTreeBrowserPlan.Phase.Commit,NexusGitHubTreeBrowserPlan.Phase.Tree};
        if(!notices.SequenceEqual(phases.SelectMany(phase=>stages.Select(stage=>new NexusGitHubTreeNativeRunner.Notice(phase,stage))))||
            !VerifyProgress(progress,phases,allowCancellation:false)||
            !settlementOrder.SequenceEqual(phases.SelectMany(phase=>new[]{(phase,false),(phase,true)})))return false;
        if(result.RetiredDocuments!=3||result.Inventory is not {Rows:3,FilesRead:0,Directories:1} inventory||
            inventory.Candidates.Count!=2||result.Receipt is null)return false;
        return VerifyLocalIndexedBatch(group,binding,result,inventory,live,revoke.Token);
    }
    // Additional observation checks only: keep the original exact wire,
    // refusal, settlement and receipt predicates (above) independent.
    // Response and NavigationCompleted may arrive in either native order.
    private static bool VerifyProgress(IReadOnlyList<NexusInventoryObservation.Progress> progress,
        IReadOnlyList<NexusGitHubTreeBrowserPlan.Phase> phases,bool allowCancellation) {
        if(progress.Count==0||progress[0]!=new NexusInventoryObservation.Progress(phases[0],NexusInventoryObservation.Stage.PlanStarted)||
            progress.Count(p=>p.Stage==NexusInventoryObservation.Stage.PlanStarted)!=1||
            progress.Any(p=>!phases.Contains(p.Phase)||!allowCancellation&&
                (p.Stage is NexusInventoryObservation.Stage.WaitCancelledObserved or NexusInventoryObservation.Stage.CancellationObserved or NexusInventoryObservation.Stage.DeadlineObserved)))
            return false;
        int previousClose=-1;
        foreach(var phase in phases) {
            var indices=progress.Select((p,i)=>(p,i)).Where(x=>x.p.Phase==phase).ToArray();
            int Single(NexusInventoryObservation.Stage stage) {
                var found=indices.Where(x=>x.p.Stage==stage).Select(x=>x.i).ToArray();
                return found.Length==1?found[0]:-1;
            }
            var ordered=new[]{NexusInventoryObservation.Stage.RequestAdmitted,NexusInventoryObservation.Stage.ResponseObserved,
                NexusInventoryObservation.Stage.ContentOpenStarted,NexusInventoryObservation.Stage.ContentOpenReturned,
                NexusInventoryObservation.Stage.BodyReadStarted,NexusInventoryObservation.Stage.BodyReadReturned,
                NexusInventoryObservation.Stage.StreamDisposeStarted,NexusInventoryObservation.Stage.StreamDisposeReturned}
                .Select(Single).ToArray();
            var navigation=Single(NexusInventoryObservation.Stage.NavigationCompletedObserved);
            var closes=indices.Where(x=>x.p.Stage is NexusInventoryObservation.Stage.CloseStarted or NexusInventoryObservation.Stage.CloseStartedInCallback)
                .Select(x=>x.i).ToArray();
            var closeReturned=Single(NexusInventoryObservation.Stage.CloseReturned);
            if(ordered.Any(i=>i<0)||ordered.Zip(ordered.Skip(1),(a,b)=>a<b).Any(ok=>!ok)||
                ordered[0]<=previousClose||navigation<=ordered[0]||closes.Length!=1||
                closes[0]<=ordered[^1]||closes[0]<=navigation||closeReturned<=closes[0])return false;
            previousClose=closeReturned;
        }
        return true;
    }

    // Actual closed native metadata receipt; synthetic local file evidence
    // exercises the pure group guards only. No fourth native request or copy.
    private static bool VerifyLocalIndexedBatch(NexusGroup group,NexusGroup.RepositoryIndexTicket binding,
        NexusGitHubTreeNativeRunner.Outcome result,NexusGitHubTreeIndex.Index inventory,int[] live,CancellationToken revoked)
    {
        if(result.Receipt is not { } receipt||!NexusGitHubTreeNativeRunner.VerifySessionLateCancellationForQa(inventory,live))return false;
        using var foreign=new CancellationTokenSource();
        if(NexusInventorySession.TryAttach(result,group,binding,1,()=>live,()=>true,foreign.Token) is not null)return false;
        var item=inventory.Candidates.Single(entry=>entry.Path=="example.cs");
        var second=inventory.Candidates.Single(entry=>entry.Path=="src/guide.md");
        var other=new NexusGroup();
        if(!other.Select([1,2],live)||!other.ReplaceIntents(2,binding.Repository,[NexusGroup.Scope.AuditRead],live)||
            other.AttachRepositoryIndex(binding,receipt,live)||
            group.AttachRepositoryIndex(binding with {},receipt,live)||
            NexusInventorySession.TryAttach(result,group,binding,3,()=>live,()=>true,revoked) is not null||
            NexusInventorySession.TryAttach(result,group,binding,1,()=>live,()=>true,revoked) is not {Eligible:2,LocallyVerified:0}||
            group.AttachRepositoryIndex(binding,receipt,live)||
            NexusInventorySession.TryAttach(result,group,binding,1,()=>live,()=>true,revoked) is not null||
            group.PrepareRepositoryIndex(1,2,binding.Repository,binding.Commit,true,live) is not null||
            group.PrepareIndexedPublicFile(binding,item,false,live) is not null||
            group.PrepareIndexedInventorySummary(binding,live) is not {Eligible:2,LocallyVerified:0,CompletedLocalBatches:0})return false;
        group.RollbackRepositoryIndex(binding with {});
        if(group.PrepareIndexedInventorySummary(binding,live) is not {Eligible:2,LocallyVerified:0})return false;
        var request=group.PrepareIndexedPublicFile(binding,item,true,live);
        if(request is null||request.Commit!=binding.Commit)return false;
        var browse=group.PrepareIndexedBrowsePage(0,null,0,live);
        var folder=group.PrepareIndexedBrowsePage(0,"src",0,live);
        if(browse is not {GroupCount:2,FileCount:2}||browse.Groups.Count!=2||
            browse.Groups.Any(groupEntry=>groupEntry.TopLevel is not ("" or "src"))||
            folder is not {FileCount:1}||folder.Files.Single().Path!=second.Path||
            group.PrepareIndexedBrowsePage(40,null,0,live) is not null||
            group.PrepareIndexedBrowsePage(0,"credentials",0,live) is not null||
            group.PrepareIndexedBrowsePage(0,null,40,live) is not null)return false;
        // A retired source may close; the recipient and its exact scope remain.
        group.Forget(1);
        int[] rotated=[2,3];
        live=rotated;
        if(!group.Select(rotated,live)||group.PrepareIndexedPublicFile(binding,item,true,live)!=request||
            group.PrepareIndexedFileBatchPlanSelection(binding,"not-listed.cs",live) is not null||
            group.BeginFileBatch(2,binding.Repository,binding.Commit,true,live)||
            group.PrepareFileBatchPlanSelection(2,binding.Repository,binding.Commit,item.Path,live) is not null)return false;
        var selection=group.PrepareIndexedFileBatchPlanSelection(binding,item.Path,live);
        var metadata=group.PrepareIndexedMetadataPreview(selection,0,live);
        if(selection is null||metadata is null||metadata.PacketBytes>NexusGroup.MaxFileBatchPacketBytes||
            !metadata.Packet.Contains("nessun contenuto di file in questo pacchetto",StringComparison.Ordinal)||
            !metadata.Packet.Contains("src/",StringComparison.Ordinal)||
            !metadata.Packet.Contains(item.Path,StringComparison.Ordinal)||
            metadata.Packet.Contains(second.Path,StringComparison.Ordinal)||
            metadata.Packet.Contains("class Example",StringComparison.Ordinal)||
            group.ConfirmIndexedMetadataCopy(metadata,false,live) is not null||
            group.ConfirmIndexedMetadataCopy(metadata with {Packet=metadata.Packet+"!"},true,live) is not null||
            group.ConfirmIndexedMetadataCopy(metadata,true,live)!=metadata.Packet||
            group.BeginPlannedFileBatch(selection,false,live)||
            !group.BeginPlannedFileBatch(selection,true,live)||
            group.ConfirmIndexedMetadataCopy(metadata,true,live) is not null)return false;
        var ticket=group.PrepareFileAudit(3,2,request,live);
        if(ticket is null)return false;
        const string text="class Example {  }\r\n";
        string Blob(string value) {
            var data=System.Text.Encoding.UTF8.GetBytes(value);
            var prefix=System.Text.Encoding.ASCII.GetBytes($"blob {data.Length}\0");
            return Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(prefix.Concat(data).ToArray())).ToLowerInvariant();
        }
        var wrong=text.Replace("Example","Renamed",StringComparison.Ordinal);
        // Same size, internally valid own blob, but wrong tree identity.
        if(group.AppendVerifiedFileBatch(ticket,new(request,Blob(wrong),wrong,wrong.Length),true,live)||
            !group.AppendVerifiedFileBatch(ticket,new(request,Blob(text),text,text.Length),true,live)||
            group.AppendVerifiedFileBatch(ticket,new(request,Blob(text),text,text.Length),true,live))return false;
        var preview=group.PrepareFileBatchPreview(live);
        if(preview is null||preview.PacketBytes>NexusGroup.MaxFileBatchPacketBytes||
            !preview.Packet.Contains("tree "+inventory.TreeSha,StringComparison.Ordinal)||
            !preview.Packet.Contains("1/2 candidati eleggibili. Questo non prova invio o analisi esterna.",StringComparison.Ordinal)||
            group.GetIndexedBatchDeliveryState(preview,live) is not {ClipboardWritten:false,OwnerDeclaredSubmitted:false}||
            group.RecordIndexedBatchOwnerDeclaration(preview,true,live)||
            group.FinishIndexedFileBatchLocally(preview,false,live)||
            group.FinishIndexedFileBatchLocally(preview with {Packet=preview.Packet+"!"},true,live)||
            !group.FinishIndexedFileBatchLocally(preview,true,live)||
            group.FinishIndexedFileBatchLocally(preview,true,live)||
            group.PrepareIndexedFileBatchPlanSelection(binding,item.Path,live) is not null||
            group.ConfirmFileBatchCopy(preview,true,live) is not null||
            group.PrepareIndexedInventorySummary(binding,live) is not {Eligible:2,LocallyVerified:1,CompletedLocalBatches:1,
                ClipboardCompletedBatches:0,OwnerDeclaredCompletedBatches:0})return false;

        // Discard a pending lot without losing the completed first batch or
        // its packet chain. Only an exact current plan may be cancelled.
        var cancelSelection=group.PrepareIndexedFileBatchPlanSelection(binding,second.Path,live);
        if(cancelSelection is null||!group.BeginPlannedFileBatch(cancelSelection,true,live))return false;
        var cancelPlan=group.PreparePlannedFileBatch(live);
        if(cancelPlan is null||!group.IsIndexedFileBatch(cancelPlan,live)||
            group.CancelIndexedFileBatch(cancelPlan,false,live)||
            group.CancelIndexedFileBatch(cancelPlan with {PendingPaths="not-listed.cs"},true,live)||
            group.ClearIndexedInventory(binding,true,live)||
            !group.CancelIndexedFileBatch(cancelPlan,true,live)||
            group.CancelIndexedFileBatch(cancelPlan,true,live)||
            group.ClearIndexedInventory(binding with {},true,live)||
            group.PrepareIndexedInventorySummary(binding,live) is not {LocallyVerified:1,CompletedLocalBatches:1})return false;
        var secondRequest=group.PrepareIndexedPublicFile(binding,second,true,live);
        var secondSelection=group.PrepareIndexedFileBatchPlanSelection(binding,second.Path,live);
        if(secondRequest is null||secondSelection is null||!group.BeginPlannedFileBatch(secondSelection,true,live))return false;
        var secondTicket=group.PrepareFileAudit(3,2,secondRequest,live);
        const string secondText="Project notes.\n";
        if(secondTicket is null||!group.AppendVerifiedFileBatch(secondTicket,
            new(secondRequest,Blob(secondText),secondText,secondText.Length),true,live))return false;
        var priorDigest=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(preview.Packet))).ToLowerInvariant();
        var next=group.PrepareFileBatchPreview(live);
        if(next is null||!next.Packet.Contains("Lotto locale 2;",StringComparison.Ordinal)||
            !next.Packet.Contains("2/2 candidati eleggibili. Questo non prova invio o analisi esterna.",StringComparison.Ordinal)||
            !next.Packet.Contains("SHA-256 pacchetto locale precedente: "+priorDigest,StringComparison.Ordinal)||
            next.Packet.Contains("class Example {  }",StringComparison.Ordinal)||
            next.Packet.Contains(item.Path,StringComparison.Ordinal)||
            group.RecordIndexedBatchClipboardSuccess(preview,live)||
            group.RecordIndexedBatchOwnerDeclaration(next,true,live)||
            // Simulated host observation only; closed QA never touches clipboard.
            !group.RecordIndexedBatchClipboardSuccess(next,live)||
            group.RecordIndexedBatchOwnerDeclaration(next,false,live)||
            !group.RecordIndexedBatchOwnerDeclaration(next,true,live)||
            !group.FinishIndexedFileBatchLocally(next,true,live)||
            group.PrepareIndexedFileBatchPlanSelection(binding,second.Path,live) is not null||
            group.PrepareIndexedInventorySummary(binding,live) is not {Eligible:2,LocallyVerified:2,CompletedLocalBatches:2,
                ClipboardCompletedBatches:1,OwnerDeclaredCompletedBatches:1})return false;

        group.RevokeIntents(2,binding.Repository,live);
        if(!group.ReplaceIntents(2,binding.Repository,[NexusGroup.Scope.AuditRead],live))return false;
        return group.PrepareIndexedInventorySummary(binding,live) is null&&
            group.PrepareIndexedPublicFile(binding,item,true,live) is null&&
            group.PrepareIndexedFileBatchPlanSelection(binding,item.Path,live) is null;
    }
}

// This partial is compiled ONLY into the disposable closed native QA executable.
// No additional native request: exercise the shared attachment boundary with
// a synthetic receipt from fixture metadata and a canceled original token.
internal static partial class NexusGitHubTreeNativeRunner
{
    internal static bool VerifySessionLateCancellationForQa(NexusGitHubTreeIndex.Index inventory,int[] live) {
        var group=new NexusGroup();
        if(!group.Select([1,2],live)||!group.ReplaceIntents(2,inventory.Repository,[NexusGroup.Scope.AuditRead],live))return false;
        var ticket=group.PrepareRepositoryIndex(1,2,inventory.Repository,inventory.Commit,true,live);
        if(ticket is null)return false;
        using var revoked=new CancellationTokenSource();
        var receipt=IssueInventoryReceipt(ticket,inventory,revoked.Token);
        if(receipt is null||!group.RepositoryIndexCurrent(ticket,live))return false;
        var result=new Outcome(inventory,3,null,false,true,receipt);
        revoked.Cancel();
        return NexusInventorySession.TryAttach(result,group,ticket,1,()=>live,()=>true,revoked.Token) is null&&
            group.RepositoryIndexCurrent(ticket,live)&&group.PrepareIndexedInventorySummary(ticket,live) is null&&
            receipt.Take(ticket) is null;
    }
}
