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
    private enum QaPhase { EnvironmentGuard, IdentityGuard, EnvironmentCreate, NormalControl, Inventory, PrivateRefusal, Revocation }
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
                if(!await Run(env,form.Handle,"fixture/inventory",true)){NoteFailure(phase);return;}
                phase=QaPhase.PrivateRefusal;
                if(!await Run(env,form.Handle,"fixture/inventory-fail",false)){NoteFailure(phase);return;}
                phase=QaPhase.Revocation;
                if(!await Run(env,form.Handle,"fixture/inventory-revoke",true,revokeAfterMetadata:true)){NoteFailure(phase);return;}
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

    private static bool _operationInUse;
    private static async Task<bool> Run(CoreWebView2Environment env,IntPtr parent,string repository,bool expected,bool revokeAfterMetadata=false)
    {
        if(_operationInUse)return false;
        _operationInUse=true;
        using var revoke=new CancellationTokenSource();
        using var plan=NexusGitHubTreeBrowserPlan.Start(new(repository,Commit,true,false,false,revoke.Token,()=>true));
        if(plan is null)return false;
        // Hold one operation across all controllers, including every native
        // open/read/disposal. If settlement is uncertain, do not release.
        var settled=true;
        var count=0;
        try {
            while(plan.PrepareDocument() is { } document) {
                settled=false;
                var outcome=await ReadDocument(env,parent,plan,document);
                settled=outcome.Settled;
                if(!settled)return false;
                if(!outcome.Accepted)return !expected&&count==0&&outcome.ExactReceiptsNoAdvance&&document.Phase==NexusGitHubTreeBrowserPlan.Phase.Metadata;
                if(!plan.RetireDocument(document,true,true))return false;
                count++;
                if(revokeAfterMetadata&&count==1) {
                    revoke.Cancel();
                    return plan.PrepareDocument() is null&&plan.TakeInventory() is null;
                }
            }
            var inventory=plan.TakeInventory();
            return expected&&count==3&&inventory is {Rows:1,FilesRead:0}&&inventory.Candidates.Count==1;
        } finally {if(settled)_operationInUse=false;}
    }

    private sealed record DocumentResult(bool Accepted,bool Settled,bool ExactReceiptsNoAdvance);
    private static async Task<DocumentResult> ReadDocument(CoreWebView2Environment env,IntPtr parent,
        NexusGitHubTreeBrowserPlan plan,NexusGitHubTreeBrowserPlan.Document document)
    {
        CoreWebView2Controller? controller=null;
        Task? physicalRead=null;
        var done=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var identity=new object();
        ulong? navigation=null;
        bool requestSeen=false,reading=false,bodyAccepted=false,navigationAccepted=false,failed=false,closed=false,exactBody=false,exactNavigation=false,exactReceiptsNoAdvance=false;
        void Fail() {
            if(failed)return;
            failed=true;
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
                if(stream is not null)try{stream.Dispose();disposalOk=true;}catch{}
                if(!disposalOk||body is null||!Live())Fail();
                else try {
                    exactBody=true;
                    bodyAccepted=plan.AcceptBody(receipt,identity,nav,document.ApiUrl,body,true);
                    // The plan failed to advance despite both exact observations.
                    // A concurrent deadline can also cause refusal; do not infer why.
                    if(!bodyAccepted){exactReceiptsNoAdvance=exactNavigation;Fail();}else Ready();
                } catch {Fail();}
            }
        }
        bool accepted=false;
        try {
            var options=env.CreateCoreWebView2ControllerOptions();
            // A unique disposable InPrivate profile per document, not a
            // possibly reused normal or earlier audit profile.
            options.ProfileName="AdsKillNexusQa-"+Guid.NewGuid().ToString("N");
            options.IsInPrivateModeEnabled=true;
            controller=await env.CreateCoreWebView2ControllerAsync(parent,options);
            controller.IsVisible=false;
            var core=controller.CoreWebView2;
            if(!Live()||!core.Profile.IsInPrivateModeEnabled||core.Profile.ProfileName!=options.ProfileName)Fail();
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
                        if(!Live()||navigation is not null||!plan.BindNavigation(document,identity,e.NavigationId,e.Uri,true,e.IsRedirected)) {
                            e.Cancel=true;Fail();return;
                        }
                        navigation=e.NavigationId;
                    } catch {e.Cancel=true;Fail();}
                };
                core.NavigationCompleted+=(_,e)=>{
                    try {
                        exactNavigation=Live()&&navigation==e.NavigationId&&core.Source==document.ApiUrl&&e.IsSuccess&&e.HttpStatusCode==200;
                        navigationAccepted=exactNavigation&&plan.NavigationCompleted(document,identity,e.NavigationId,core.Source,true);
                        if(!navigationAccepted){exactReceiptsNoAdvance=exactNavigation&&exactBody;Fail();}else Ready();
                    }catch{Fail();}
                };
                core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All,CoreWebView2WebResourceRequestSourceKinds.All);
                core.WebResourceRequested+=(_,e)=>{
                    try {
                        if(e.Request.Uri==document.ApiUrl&&Live()&&navigation is ulong nav&&!requestSeen&&
                            !HasCredentials(e.Request.Headers)&&
                            plan.AllowDocumentRequest(document,identity,nav,e.Request.Uri,e.Request.Method,
                                e.ResourceContext==CoreWebView2WebResourceContext.Document)) {requestSeen=true;return;}
                        if(e.Request.Uri==document.ApiUrl)Fail();
                    }catch{Fail();}
                    e.Response=env.CreateWebResourceResponse(null,403,"Denied","Content-Type: text/plain\r\nCache-Control: no-store\r\n");
                };
                core.WebResourceResponseReceived+=(_,e)=>{
                    try {
                        if(e.Request.Uri!=document.ApiUrl)return; // denied subresources never admitted
                        // This post-response presence check observes committed
                        // headers, not pre-wire anonymity. Server-side fixed
                        // boolean receipts are required in the closed fixture.
                        if(!Live()||!requestSeen||reading||navigation is not ulong nav||HasCredentials(e.Request.Headers)) {Fail();return;}
                        var headers=e.Response.Headers;
                        if(!Single(headers,"Content-Type",out var type)||!Single(headers,"Content-Length",out var length)||
                            !Single(headers,"Content-Encoding",out var encoding)) {Fail();return;}
                        var receipt=plan.AdmitResponse(document,identity,nav,e.Request.Uri,e.Request.Method,e.Response.StatusCode,
                            true,type,length,encoding,headers.Contains("Transfer-Encoding"));
                        if(receipt is null){Fail();return;}
                        reading=true;
                        physicalRead=Read(e.Response,receipt,nav);
                    }catch{Fail();}
                };
                if(Live())core.Navigate(document.ApiUrl);
                try {accepted=await done.Task.WaitAsync(plan.Cancellation);}catch(OperationCanceledException){Fail();}
            }
        } catch {Fail();}
        finally {
            // Actual pending native open/read remains owned even after deadline.
            // No second controller until stream disposal and Close returned.
            // A hung native operation belongs to the disposable runner watchdog.
            if(physicalRead is not null)try{await physicalRead;}catch{Fail();}
            if(controller is not null)try{controller.Close();closed=true;}catch{Fail();}
        }
        // Close is not attestation of shared browser-process/network drain.
        // On unknown state fail closed; this QA result cannot activate production.
        return new(accepted&&!failed&&Live()&&closed,closed&&(physicalRead is null||physicalRead.IsCompletedSuccessfully),exactReceiptsNoAdvance);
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
    private static byte[]? ReadExact(Stream stream,int declared,CancellationToken cancel) {
        var bytes=new byte[declared];int count=0;
        while(count<bytes.Length) {
            cancel.ThrowIfCancellationRequested();
            var n=stream.Read(bytes,count,bytes.Length-count);
            if(n<=0||n>bytes.Length-count)return null;
            count+=n;
        }
        cancel.ThrowIfCancellationRequested();
        return stream.ReadByte()==-1?bytes:null;
    }
}
