using Microsoft.Web.WebView2.Core;

namespace AdsKill.Windows;

// Shared ownership only: file and inventory routes must not overlap. The
// native file read continues holding its existing ReadFlight after UI timeout.
internal static class NexusPublicAuditLease
{
    internal sealed class ProfileTicket { }
    private static ProfileTicket? _profileInUse;
    internal static readonly NexusGitHubFile.ReadFlight<bool> FileRead = new();
    internal static ProfileTicket? TryAcquireProfile() {
        var ticket=new ProfileTicket();
        return Interlocked.CompareExchange(ref _profileInUse,ticket,null) is null?ticket:null;
    }
    internal static bool ReleaseProfile(ProfileTicket ticket)=>ReferenceEquals(
        Interlocked.CompareExchange(ref _profileInUse,null,ticket),ticket);
    internal static void ReleaseInventoryProfileIfSettled(ProfileTicket ticket,bool settled) {if(settled)ReleaseProfile(ticket);}
}

// Shared native metadata runner. Currently used ONLY by the closed hosted QA.
// No environment creation, proxy overrides, fixture host mapping, UI, file
// content or outbound AI send. The future caller must provide the established
// OS-routed environment and its own proven, live owner authority.
internal static partial class NexusGitHubTreeNativeRunner
{
    internal enum Stage { Preparing, RequestAdmitted, ResponseAdmitted, Retired,
        NativeUnavailable, NavigationRefused, RequestRefused, ResponseRefused,
        EncodedResponseRefused, FramingRefused, BodyRefused, PayloadRefused,
        DeadlineOrRevoked, SettlementRefused }
    internal sealed record Notice(NexusGitHubTreeBrowserPlan.Phase Phase,Stage Stage);
    private static void Report(Action<Notice>? observer,Notice notice) {
        try {observer?.Invoke(notice);} catch {/* diagnostics never changes authority */}
    }
    internal sealed record Outcome(NexusGitHubTreeIndex.Index? Inventory,int RetiredDocuments,
        NexusGitHubTreeBrowserPlan.Phase? RefusedPhase,bool ExactReceiptsNoAdvance,bool Settled,InventoryReceipt? Receipt=null);
    internal static async Task<Outcome> Run(CoreWebView2Environment env,IntPtr parent,
        NexusGitHubTreeBrowserPlan.Scope scope,Action<int>? afterRetired=null,NexusGroup.RepositoryIndexTicket? binding=null,
        Action<Notice>? observer=null)
    {
        if(Thread.CurrentThread.GetApartmentState()!=ApartmentState.STA||
           SynchronizationContext.Current is not System.Windows.Forms.WindowsFormsSynchronizationContext)
            return new(null,0,null,false,false);
        var plan=NexusGitHubTreeBrowserPlan.Start(scope);
        if(plan is null)return new(null,0,null,false,true);
        var ticket=NexusPublicAuditLease.TryAcquireProfile();
        if(ticket is null){plan.Dispose();return new(null,0,null,false,true);}
        var settled=true;
        var count=0;
        NexusGitHubTreeIndex.Index? inventory=null;
        bool current=false;
        try {
            // A prior file tab may have closed while its native read is still
            // pending. No new controller before that actual operation settles.
            if(NexusPublicAuditLease.FileRead.IsBusy)return new(null,0,null,false,true);
            while(plan.PrepareDocument() is { } document) {
                settled=false;
                Report(observer,new(document.Phase,Stage.Preparing));
                var outcome=await ReadDocument(env,parent,plan,document,observer);
                settled=outcome.Settled;
                if(!settled||!outcome.Accepted)
                    return new(null,count,document.Phase,outcome.ExactReceiptsNoAdvance,settled);
                if(!plan.RetireDocument(document,true,true)) {
                    Report(observer,new(document.Phase,Stage.SettlementRefused));
                    return new(null,count,document.Phase,false,settled);
                }
                count++;
                Report(observer,new(document.Phase,Stage.Retired));
                // Optional closed-QA observer, after retirement only. It can
                // revoke the scope before the next typed document is prepared.
                afterRetired?.Invoke(count);
            }
            inventory=plan.TakeInventory();
            current=ScopeStillCurrent(scope,plan.Cancellation);
        } finally {
            // If owner-thread disposal throws, do not release an uncertain lease.
            plan.Dispose();
            NexusPublicAuditLease.ReleaseInventoryProfileIfSettled(ticket,settled);
        }
        // Mint only after actual document retirement and plan disposal. Its
        // token is canceled by Dispose, so recheck the external scope only.
        // This does not attest shared process/network drain or activate a route.
        if(inventory is null || count!=3 || !settled || !current ||
            !ScopeStillCurrent(scope,CancellationToken.None))return new(null,count,null,false,settled);
        var receipt=binding is not null &&
            string.Equals(binding.Repository,inventory.Repository,StringComparison.OrdinalIgnoreCase) &&
            binding.Commit==inventory.Commit ? IssueInventoryReceipt(binding,inventory,scope.Revoked) : null;
        if((binding is not null && receipt is null) || !ScopeStillCurrent(scope,CancellationToken.None))
            return new(null,count,null,false,settled);
        return new(inventory,count,null,false,settled,receipt);
    }

    private sealed record DocumentResult(bool Accepted,bool Settled,bool ExactReceiptsNoAdvance);
    private static async Task<DocumentResult> ReadDocument(CoreWebView2Environment env,IntPtr parent,
        NexusGitHubTreeBrowserPlan plan,NexusGitHubTreeBrowserPlan.Document document,Action<Notice>? observer)
    {
        CoreWebView2Controller? controller=null;
        Task? physicalRead=null;
        var done=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var identity=new object();
        ulong? navigation=null;
        bool requestSeen=false,reading=false,bodyAccepted=false,navigationAccepted=false,failed=false,closed=false,exactBody=false,exactNavigation=false,exactReceiptsNoAdvance=false,disposalUncertain=false;
        Stage firstFailure=Stage.NativeUnavailable;
        Stage? observedFramingRefusal=null;
        void Fail(Stage failure=Stage.NativeUnavailable) {
            if(failed)return;
            failed=true;firstFailure=failure;
            try {plan.Abort();}catch {}
            done.TrySetResult(false);
        }
        void Ready(){if(!failed&&bodyAccepted&&navigationAccepted)done.TrySetResult(true);}
        bool Live()=>!failed&&!plan.Cancellation.IsCancellationRequested;
        async Task Read(CoreWebView2WebResourceResponseView response,NexusGitHubTreeBrowserPlan.Response receipt,ulong nav) {
            Stream? stream=null;
            byte[]? body=null;
            bool disposalOk=false;
            try {
                stream=await response.GetContentAsync();
                if(stream is null)return;
                body=await Task.Run(()=>ReadExact(stream,receipt.DeclaredBytes,plan.Cancellation));
            } catch {} finally {
                if(stream is not null)try{stream.Dispose();disposalOk=true;}catch{disposalUncertain=true;}
                if(!disposalOk||body is null||!Live())Fail(Live()?Stage.BodyRefused:Stage.DeadlineOrRevoked);
                else try {
                    exactBody=true;
                    bodyAccepted=plan.AcceptBody(receipt,identity,nav,document.ApiUrl,body,true);
                    // The plan failed to advance despite both exact observations.
                    // A concurrent deadline can also cause refusal; do not infer why.
                    if(!bodyAccepted){exactReceiptsNoAdvance=exactNavigation;Fail(Stage.PayloadRefused);}else Ready();
                } catch {Fail(Stage.BodyRefused);}
            }
        }
        bool accepted=false;
        try {
            var options=env.CreateCoreWebView2ControllerOptions();
            // Exactly the existing product's exclusive InPrivate profile.
            // Its behavior across controllers must be qualified by closed QA.
            options.ProfileName=NexusGitHubFile.IsolatedProfileName;
            options.IsInPrivateModeEnabled=true;
            controller=await env.CreateCoreWebView2ControllerAsync(parent,options);
            controller.IsVisible=false;
            var core=controller.CoreWebView2;
            if(!Live()||!NexusGitHubFile.IsIsolatedProfile(core.Profile.ProfileName,core.Profile.IsInPrivateModeEnabled)||core.Profile.ProfileName!=options.ProfileName)Fail();
            else {
                core.Settings.IsScriptEnabled=false;
                core.Settings.AreHostObjectsAllowed=false;
                core.Settings.IsWebMessageEnabled=false;
                core.Settings.AreDevToolsEnabled=false;
                core.Settings.IsPasswordAutosaveEnabled=false;
                core.Settings.IsGeneralAutofillEnabled=false;
                core.BasicAuthenticationRequested+=(_,e)=>{e.Cancel=true;Fail();};
                core.ClientCertificateRequested+=(_,e)=>{e.Cancel=true;e.Handled=true;Fail();};
                core.NewWindowRequested+=(_,e)=>{e.Handled=true;Fail();};
                core.FrameNavigationStarting+=(_,e)=>{e.Cancel=true;Fail();};
                core.DownloadStarting+=(_,e)=>{e.Cancel=true;Fail();};
                core.PermissionRequested+=(_,e)=>{e.State=CoreWebView2PermissionState.Deny;Fail();};
                core.NavigationStarting+=(_,e)=>{
                    try {
                        if(!Live()||navigation is not null||!plan.BindNavigation(document,identity,e.NavigationId,e.Uri,e.NavigationKind==CoreWebView2NavigationKind.NewDocument,e.IsRedirected)) {
                            e.Cancel=true;Fail(Stage.NavigationRefused);return;
                        }
                        navigation=e.NavigationId;
                    } catch {e.Cancel=true;Fail(Stage.NavigationRefused);}
                };
                core.NavigationCompleted+=(_,e)=>{
                    try {
                        exactNavigation=Live()&&navigation==e.NavigationId&&core.Source==document.ApiUrl&&e.IsSuccess&&e.HttpStatusCode==200;
                        navigationAccepted=exactNavigation&&plan.NavigationCompleted(document,identity,e.NavigationId,core.Source,true);
                        if(!navigationAccepted){exactReceiptsNoAdvance=exactNavigation&&exactBody;Fail(exactNavigation?Stage.PayloadRefused:Stage.NavigationRefused);}else Ready();
                    }catch{Fail(Stage.NavigationRefused);}
                };
                core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All,CoreWebView2WebResourceRequestSourceKinds.All);
                core.WebResourceRequested+=(_,e)=>{
                    try {
                        if(e.Request.Uri==document.ApiUrl&&Live()&&navigation is ulong nav&&!requestSeen&&
                            !HasCredentials(e.Request.Headers)&&
                            plan.AllowDocumentRequest(document,identity,nav,e.Request.Uri,e.Request.Method,
                                e.ResourceContext==CoreWebView2WebResourceContext.Document)) {
                            requestSeen=true;Report(observer,new(document.Phase,Stage.RequestAdmitted));return;
                        }
                        if(e.Request.Uri==document.ApiUrl)Fail(Stage.RequestRefused);
                    }catch{Fail(Stage.RequestRefused);}
                    e.Response=env.CreateWebResourceResponse(null,403,"Denied","Content-Type: text/plain\r\nCache-Control: no-store\r\n");
                };
                core.WebResourceResponseReceived+=(_,e)=>{
                    try {
                        if(e.Request.Uri!=document.ApiUrl)return; // denied subresources never admitted
                        // This post-response presence check observes committed
                        // headers, not pre-wire anonymity. Server-side fixed
                        // boolean receipts are required in the closed fixture.
                        if(!Live()||!requestSeen||reading||navigation is not ulong nav||HasCredentials(e.Request.Headers)) {Fail(Stage.ResponseRefused);return;}
                        var headers=e.Response.Headers;
                        if(!Single(headers,"Content-Type",out var type)||!Single(headers,"Content-Length",out var length)||
                            !Single(headers,"Content-Encoding",out var encoding)) {Fail(Stage.FramingRefused);return;}
                        var transferEncoded=headers.Contains("Transfer-Encoding");
                        // The unchanged plan necessarily refuses these observations. Record
                        // only their enum before AdmitResponse cancels the plan; its
                        // cancellation continuation may otherwise win the diagnostic race.
                        observedFramingRefusal=null;
                        if(e.Request.Method=="GET"&&e.Response.StatusCode==200) {
                            if(encoding is not null&&!string.Equals(encoding,"identity",StringComparison.OrdinalIgnoreCase))
                                observedFramingRefusal=Stage.EncodedResponseRefused;
                            else if(transferEncoded||length is null)observedFramingRefusal=Stage.FramingRefused;
                        }
                        var receipt=plan.AdmitResponse(document,identity,nav,e.Request.Uri,e.Request.Method,e.Response.StatusCode,
                            true,type,length,encoding,transferEncoded);
                        if(receipt is null) {
                            Fail(observedFramingRefusal??Stage.ResponseRefused);
                            return;
                        }
                        observedFramingRefusal=null;
                        reading=true;Report(observer,new(document.Phase,Stage.ResponseAdmitted));
                        physicalRead=Read(e.Response,receipt,nav);
                    }catch{Fail(Stage.ResponseRefused);}
                };
                if(Live())core.Navigate(document.ApiUrl);
                try {accepted=await done.Task.WaitAsync(plan.Cancellation);}catch(OperationCanceledException){Fail(Stage.DeadlineOrRevoked);}
            }
        } catch {Fail();}
        finally {
            // Actual pending native open/read remains owned even after deadline.
            // No second controller until stream disposal and Close returned.
            // A hung native operation belongs to the disposable runner watchdog.
            if(physicalRead is not null)try{await physicalRead;}catch{Fail(Stage.SettlementRefused);}
            if(controller is not null)try{controller.Close();closed=true;}catch{Fail(Stage.SettlementRefused);}
        }
        // Close is not attestation of shared browser-process/network drain.
        // On unknown state fail closed; this receipt cannot activate production.
        var acceptedDocument=accepted&&!failed&&Live()&&closed;
        var settled=closed&&!disposalUncertain&&(physicalRead is null||physicalRead.IsCompletedSuccessfully);
        // Report exactly one terminal refusal only after the actual operation has
        // settled (or settlement is known unavailable). The plan can cancel
        // synchronously before its caller records the exact body/navigation
        // result; use that already-proven refusal over the cancellation race.
        if(!acceptedDocument||!settled) {
            var terminal=!settled?(controller is null?Stage.NativeUnavailable:Stage.SettlementRefused):
                exactReceiptsNoAdvance?Stage.PayloadRefused:observedFramingRefusal??firstFailure;
            Report(observer,new(document.Phase,terminal));
        }
        return new(acceptedDocument,settled,exactReceiptsNoAdvance);
    }
    private static bool HasCredentials(CoreWebView2HttpRequestHeaders headers)=>
        headers.Contains("Cookie")||headers.Contains("Authorization")||headers.Contains("Proxy-Authorization");
    private static bool Single(CoreWebView2HttpResponseHeaders headers,string name,out string? value) {
        value=null;
        if(!headers.Contains(name))return true;
        using var iter=headers.GetHeaders(name);
        if(!iter.MoveNext())return false;
        var item=iter.Current;
        if(!string.Equals(item.Key,name,StringComparison.OrdinalIgnoreCase)||iter.MoveNext())return false;
        value=item.Value;return true;
    }
    internal static byte[]? ReadExact(Stream stream,int declared,CancellationToken cancel) {
        if(declared<1||declared>NexusGitHubTreeIndex.MaxTreeBytes)return null;
        // WebView2's stream may implement zero destination offset only,
        // as the existing single-file path's regression fixtures demonstrate.
        // Read exactly the declared content plus a one-byte EOF probe.
        var bytes=new byte[declared];
        var scratch=new byte[Math.Min(declared,65536)];
        int count=0;
        while(count<bytes.Length) {
            cancel.ThrowIfCancellationRequested();
            var requested=Math.Min(scratch.Length,bytes.Length-count);
            var n=stream.Read(scratch,0,requested);
            if(n<=0||n>requested)return null;
            Buffer.BlockCopy(scratch,0,bytes,count,n);
            count+=n;
        }
        cancel.ThrowIfCancellationRequested();
        return stream.Read(scratch,0,1)==0?bytes:null;
    }
}
