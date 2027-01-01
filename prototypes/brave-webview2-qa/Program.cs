using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

static class Native {
    private const string Lib="aivexus_brave_filter_prototype";
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl,EntryPoint="adskill_filter_new")]
    private static extern nint New(byte[] rules,nuint n,byte[] allow,nuint a);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl,EntryPoint="adskill_filter_decide")]
    internal static extern byte Decide(FilterHandle h,byte[] s,nuint sn,byte[] t,nuint tn,byte kind,byte get,byte admitted);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl,EntryPoint="adskill_filter_free")]
    internal static extern void Free(nint h);
    internal static FilterHandle Open(string rules){
        byte[] b=Encoding.UTF8.GetBytes(rules);return new FilterHandle(New(b,(nuint)b.Length,[],0));
    }
}
sealed class FilterHandle:SafeHandleZeroOrMinusOneIsInvalid {
    internal FilterHandle(nint h):base(true)=>SetHandle(h);
    protected override bool ReleaseHandle(){Native.Free(handle);return true;}
    internal byte Decide(string source,string target,byte kind,byte admitted=1){
        byte[] s=Encoding.UTF8.GetBytes(source),t=Encoding.UTF8.GetBytes(target);
        return Native.Decide(this,s,(nuint)s.Length,t,(nuint)t.Length,kind,1,admitted);
    }
}
sealed class Page {
    internal WebView2 View=new(){Dock=DockStyle.Fill};
    internal string Doc;
    internal bool Owner,Served,Committed,Issued;
    internal ulong NavId;
    internal int Frames;
    internal TaskCompletionSource<bool> Ready=new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal Page(string doc,bool owner){Doc=doc;Owner=owner;}
}
sealed class Lab:Form {
    const string Reader="https://reader.example.com";
    const string Ads="https://ads.example.net";
    readonly string token=Guid.NewGuid().ToString("N");
    readonly string other=Guid.NewGuid().ToString("N");
    readonly FilterHandle filter;
    readonly string profile;
    readonly Page owner,secondary;
    readonly Dictionary<string,(string Name,CoreWebView2WebResourceContext Kind,byte Type,byte Want)> expected=new();
    readonly Dictionary<string,byte> decisions=new();
    readonly Dictionary<string,(string Page,CoreWebView2WebResourceContext Kind,CoreWebView2WebResourceRequestSourceKinds Source)> negative=new();
    readonly List<MemoryStream> streams=new();
    readonly byte[] png;
    string frameDoc,workerScript,frameCopy,workerCopy,copyTarget;
    bool mediaSeen,workerServed,frameServed;
    int matcherCalls,deniedUnexpected,guardProof;
    Exception? handlerError;
    internal int ExitCode=1;
    internal Lab(FilterHandle engine,string temp){
        filter=engine;profile=temp;Text="Synthetic WebView2 attributed request lab";Width=900;Height=450;
        owner=new Page($"{Reader}/qa/{token}/owner.html",true);
        secondary=new Page($"{Reader}/qa/{other}/secondary.html",false);
        frameDoc=$"{Reader}/qa/{other}/frame.html";workerScript=$"{Reader}/qa/{other}/worker.js";
        frameCopy=$"{Ads}/copy/{token}/frame.png";workerCopy=$"{Ads}/copy/{token}/worker.png";copyTarget=$"{Ads}/copy/{token}/direct.png";
        Add("adImage",$"{Ads}/banner/{token}/ad.png",CoreWebView2WebResourceContext.Image,1,1);
        Add("adScript",$"{Ads}/script/{token}/ad.js",CoreWebView2WebResourceContext.Script,2,1);
        Add("exception",$"{Ads}/essential.png/{token}",CoreWebView2WebResourceContext.Image,1,0);
        Add("auth",$"{Ads}/login/{token}/icon.png",CoreWebView2WebResourceContext.Image,1,0);
        Add("contentImage",$"{Reader}/content/{token}/chapter.png",CoreWebView2WebResourceContext.Image,1,0);
        Add("contentScript",$"{Reader}/content/{token}/script.js",CoreWebView2WebResourceContext.Script,2,0);
        Add("media",$"{Ads}/media/{token}/silence.wav",CoreWebView2WebResourceContext.Media,0,0);
        // Exact owner-registered capability, intentionally unused in owner to avoid cached response ambiguity.
        Add("unusedCopy",copyTarget,CoreWebView2WebResourceContext.Image,1,1);
        using var bitmap=new Bitmap(1,1);bitmap.SetPixel(0,0,Color.Green);
        using var ms=new MemoryStream();bitmap.Save(ms,ImageFormat.Png);png=ms.ToArray();
        var split=new SplitContainer(){Dock=DockStyle.Fill,Orientation=Orientation.Vertical};
        split.Panel1.Controls.Add(owner.View);split.Panel2.Controls.Add(secondary.View);Controls.Add(split);
        Shown+=async (_,_)=>{
            try{await Run();ExitCode=0;}
            catch(Exception e){Console.Error.WriteLine("WEBVIEW_LAB_FAILURE "+e);}
            finally{Close();}
        };
    }
    void Add(string name,string uri,CoreWebView2WebResourceContext k,byte t,byte w)=>expected.Add(uri,(name,k,t,w));
    string Url(string name)=>expected.Single(p=>p.Value.Name==name).Key;
    static void Check(bool yes,string msg){if(!yes)throw new InvalidOperationException(msg);}
    static string Js(string s)=>JsonSerializer.Serialize(s);
    static string Csp(bool primary)=>primary?
       "default-src 'none'; script-src https://reader.example.com https://ads.example.net; img-src https://reader.example.com https://ads.example.net; media-src https://ads.example.net; frame-src 'none'; worker-src 'none'; connect-src 'none'; object-src 'none'; base-uri 'none'; form-action 'none'":
       "default-src 'none'; script-src 'self'; img-src https://ads.example.net; worker-src 'self'; frame-src 'self'; object-src 'none'; base-uri 'none'; form-action 'none'";
    void Respond(Page p,CoreWebView2WebResourceRequestedEventArgs e,int code,string mime,byte[] body,string extra=""){
        var stream=new MemoryStream(body,false);streams.Add(stream);
        e.Response=p.View.CoreWebView2.Environment.CreateWebResourceResponse(stream,code,
            code==200?"OK":code==204?"No Content":"Forbidden",
            $"Content-Type: {mime}\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\n{extra}");
    }
    void Html(Page p,CoreWebView2WebResourceRequestedEventArgs e,string body,string csp)=>
        Respond(p,e,200,"text/html; charset=utf-8",Encoding.UTF8.GetBytes("<!doctype html><meta charset=utf-8><body>"+body+"</body>"),
            "Content-Security-Policy: "+csp+"\r\n");
    void Request(Page p,CoreWebView2WebResourceRequestedEventArgs e){
        string uri=e.Request.Uri;
        try{
            // The closed transport is independently deny-by-default. Never let a URI resolve publicly.
            if(e.Request.Method!="GET"||uri.Length>1024){deniedUnexpected++;Respond(p,e,403,"text/plain",[]);return;}
            if(uri==p.Doc && e.ResourceContext==CoreWebView2WebResourceContext.Document &&
                e.RequestedSourceKind==CoreWebView2WebResourceRequestSourceKinds.Document && !p.Committed){
                p.Served=true;Html(p,e,"<p>Closed test document</p>",Csp(p.Owner));return;
            }
            if(!p.Owner&&(uri==frameDoc||uri==workerScript))Console.WriteLine($"WEBVIEW_SECONDARY_ROUTE {(uri==frameDoc?"frame":"worker")} kind={e.ResourceContext} source={e.RequestedSourceKind} committed={p.Committed}");
            if(!p.Owner && p.Committed && uri==frameDoc && e.ResourceContext==CoreWebView2WebResourceContext.Document){
                frameServed=true;Html(p,e,$"<img src='{frameCopy}'>","default-src 'none'; img-src https://ads.example.net; object-src 'none'; base-uri 'none'");return;
            }
            if(!p.Owner && p.Committed && uri==workerScript && e.ResourceContext==CoreWebView2WebResourceContext.Script){
                workerServed=true;Respond(p,e,200,"application/javascript",Encoding.UTF8.GetBytes($"fetch({Js(workerCopy)},{{mode:'no-cors'}}).catch(()=>{{}});"),
                    "Content-Security-Policy: default-src 'none'; connect-src https://ads.example.net\r\n");return;
            }
            // The copied image is an exact registered owner resource. No attribution inherited by a second View.
            if(!p.Owner && (uri==copyTarget||uri==frameCopy||uri==workerCopy)){
                string label=uri==copyTarget?"copied":uri==frameCopy?"iframe":"worker";
                if(negative.TryAdd(label,("secondary",e.ResourceContext,e.RequestedSourceKind)))Console.WriteLine($"WEBVIEW_NEGATIVE_EVENT {label} {e.ResourceContext} {e.RequestedSourceKind} NO_MATCHER");
                Respond(p,e,403,"text/plain",[]);return;
            }
            if(p.Owner && expected.TryGetValue(uri,out var r)){
                // Only test-created, already committed and script-issued top-level requests in the
                // frame/worker-free owner page. A token alone or current top-level URL is NOT proof.
                if(!p.Committed||!p.Issued||p.Frames!=0||p.View.CoreWebView2.Source!=p.Doc||
                   e.RequestedSourceKind!=CoreWebView2WebResourceRequestSourceKinds.Document||
                   e.ResourceContext!=r.Kind){deniedUnexpected++;Respond(p,e,403,"text/plain",[]);return;}
                if(r.Type==0){mediaSeen=true;Respond(p,e,204,"audio/wav",[]);return;}
                Check(!decisions.ContainsKey(r.Name),"unexpected duplicate attributed event");
                matcherCalls++;
                byte d=filter.Decide(p.Doc,uri,r.Type);
                decisions.Add(r.Name,d);
                Check(d==r.Want,"native matcher decision mismatch "+r.Name);
                Console.WriteLine($"WEBVIEW_NATIVE_DECISION {r.Name} {e.ResourceContext} {e.RequestedSourceKind} {d}");
                if(d==1){Respond(p,e,204,"text/plain",[]);return;}
                if(d!=0){Respond(p,e,403,"text/plain",[]);return;}
                if(r.Kind==CoreWebView2WebResourceContext.Image){Respond(p,e,200,"image/png",png);return;}
                Respond(p,e,200,"application/javascript",Encoding.UTF8.GetBytes(r.Name=="adScript"?"window.qaAdScript = true;":"window.qaContentScript = true;"));return;
            }
            deniedUnexpected++;Respond(p,e,403,"text/plain",[]);
        } catch(Exception ex){handlerError=ex;try{Respond(p,e,403,"text/plain",[]);}catch{}}
    }
    async Task Setup(Page p,CoreWebView2Environment env){
        await p.View.EnsureCoreWebView2Async(env);
        var c=p.View.CoreWebView2;
        c.Settings.AreDevToolsEnabled=false;c.Settings.AreHostObjectsAllowed=false;c.Settings.IsWebMessageEnabled=false;
        c.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All,CoreWebView2WebResourceRequestSourceKinds.All);
        c.WebResourceRequested+=(_,e)=>Request(p,e);
        c.NavigationStarting+=(_,e)=>{
            p.Committed=false;p.Issued=false;p.Served=false;
            if(e.Uri!=p.Doc){e.Cancel=true;return;}p.NavId=e.NavigationId;
        };
        c.NavigationCompleted+=(_,e)=>{
            if(p.NavId!=e.NavigationId||p.NavId==0)return;
            bool ok=e.IsSuccess&&p.Served&&c.Source==p.Doc;
            p.Committed=ok;p.Ready.TrySetResult(ok);
        };
        c.FrameCreated+=(_,e)=>{p.Frames++;Console.WriteLine($"WEBVIEW_FRAME_CREATED owner={p.Owner} count={p.Frames}");if(p.Owner){p.Committed=false;p.Issued=false;}};
        c.NewWindowRequested+=(_,e)=>e.Handled=true;
        c.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
        c.DownloadStarting+=(_,e)=>e.Cancel=true;
        c.Navigate(p.Doc);
        Check(await p.Ready.Task.WaitAsync(TimeSpan.FromSeconds(25)),"fixture navigation not committed and served");
    }
    async Task Wait(Func<bool> done,string reason){
        var until=DateTime.UtcNow.AddSeconds(25);
        while(!done()&&DateTime.UtcNow<until){if(handlerError!=null)throw handlerError;await Task.Delay(40);}
        if(handlerError!=null)throw handlerError;
        Check(done(),reason);
    }
    async Task Run(){
        Check(filter.Decide(owner.Doc,Url("adImage"),1,0)==2,"browser DENY precondition");guardProof++;
        string ver=CoreWebView2Environment.GetAvailableBrowserVersionString();
        Console.WriteLine("WEBVIEW_RUNTIME "+ver);
        Check(!string.IsNullOrEmpty(ver),"preinstalled runtime required");
        var env=await CoreWebView2Environment.CreateAsync(null,profile,
            new CoreWebView2EnvironmentOptions("--host-resolver-rules=\"MAP * ~NOTFOUND\" --no-proxy-server --disable-background-networking"));
        await Setup(owner,env);await Setup(secondary,env);
        Check(owner.Frames==0&&owner.Committed&&secondary.Committed,"closed owner not ready");
        Check(owner.View.CoreWebView2.Profile.ProfileName==secondary.View.CoreWebView2.Profile.ProfileName,"different profile");
        owner.Issued=true;
        var script=new StringBuilder("window.qa={};function img(n,u){let i=new Image();i.onload=()=>qa[n]='load';i.onerror=()=>qa[n]='error';i.src=u;document.body.append(i)}function scr(n,u){let i=document.createElement('script');i.onload=()=>qa[n]='load';i.onerror=()=>qa[n]='error';i.src=u;document.body.append(i)}");
        foreach(var n in new[]{"adImage","exception","auth","contentImage"})script.Append($"img({Js(n)},{Js(Url(n))});");
        foreach(var n in new[]{"adScript","contentScript"})script.Append($"scr({Js(n)},{Js(Url(n))});");
        script.Append($"let m=document.createElement('audio');m.preload='metadata';m.src={Js(Url("media"))};document.body.append(m);m.load();");
        await owner.View.CoreWebView2.ExecuteScriptAsync("(()=>{"+script+";return true})()");
        await Wait(()=>decisions.Count==6&&mediaSeen,"missing actual native subresource events");
        Dictionary<string,string>? state=null;var until=DateTime.UtcNow.AddSeconds(25);
        while(DateTime.UtcNow<until){
            var v=await owner.View.CoreWebView2.ExecuteScriptAsync("JSON.stringify(window.qa||{})");
            state=JsonSerializer.Deserialize<Dictionary<string,string>>(JsonSerializer.Deserialize<string>(v)??"{}");
            if(state?.Count==6)break;await Task.Delay(60);
        }
        Check(state?.Count==6,"dom completion missing");
        Check(state!["adImage"]=="error"&&state["exception"]=="load"&&state["auth"]=="load"&&state["contentImage"]=="load"&&state["contentScript"]=="load","actual DOM image/script outcome mismatch");
        Check(await owner.View.CoreWebView2.ExecuteScriptAsync("window.qaContentScript===true")=="true","normal content script did not execute");
        Check(decisions["adScript"]==1&&(state["adScript"] is "load" or "error")&&await owner.View.CoreWebView2.ExecuteScriptAsync("window.qaAdScript!==true")=="true","ad script native block missing");
        // Body for blocked script is EMPTY, no marker; positive native decision receipt separately observed.
        Console.WriteLine("WEBVIEW_DOM_PASS blocked_image exception auth content media_neutral");
        // All of these are host-owned test scripts, in a DIFFERENT view sharing environment/profile.
        await secondary.View.CoreWebView2.ExecuteScriptAsync($"(()=>{{window.qaNeg={{csp:[]}};document.addEventListener('securitypolicyviolation',e=>qaNeg.csp.push(e.violatedDirective));let i=new Image();i.onload=()=>qaNeg.copy='load';i.onerror=()=>qaNeg.copy='error';i.src={Js(copyTarget)};document.body.append(i);let f=document.createElement('iframe');f.onload=()=>qaNeg.frame='load';f.onerror=()=>qaNeg.frame='error';f.src={Js(frameDoc)};document.body.append(f);try{{window.qaWorker=new Worker({Js(workerScript)});window.qaWorker.onerror=()=>qaNeg.worker='error';qaNeg.worker='created'}}catch(e){{qaNeg.worker=e.name}}return true}})()");
        try{await Wait(()=>negative.Count==3&&frameServed&&workerServed&&secondary.Frames>0,"cross-tab/iframe/worker evidence missing");}
        finally{
            Console.WriteLine($"WEBVIEW_SECONDARY_STATE copied={negative.ContainsKey("copied")} iframe={negative.ContainsKey("iframe")} worker={negative.ContainsKey("worker")} frameServed={frameServed} workerServed={workerServed} frames={secondary.Frames} committed={secondary.Committed} denied={deniedUnexpected}");
            Console.WriteLine("WEBVIEW_SECONDARY_JS "+await secondary.View.CoreWebView2.ExecuteScriptAsync("JSON.stringify(window.qaNeg||{})"));
        }
        foreach(var (label,x) in negative)Console.WriteLine($"WEBVIEW_UNATTRIBUTED {label} {x.Page} {x.Kind} {x.Source} NO_MATCHER");
        Check(matcherCalls==6&&guardProof==1&&owner.Frames==0&&owner.Committed,"matcher escaped explicit owner scope");
        Console.WriteLine($"WEBVIEW_FIXTURE_PASS calls={matcherCalls} negative={negative.Count} denied_unexpected={deniedUnexpected} media_neutral={mediaSeen}");
        Console.WriteLine("WEBVIEW_GENERIC_SITE_ATTRIBUTION_NO_GO: Document source kind is not a frame/navigation initiator identity.");
    }
}
static class Program {
    [STAThread] static int Main(string[] args){
        if(args.Length!=2||!Path.IsPathFullyQualified(args[0])||!File.Exists(args[0])||
            Path.GetFileName(args[0])!="aivexus_brave_filter_prototype.dll"||!Path.IsPathFullyQualified(args[1])||
            RuntimeInformation.ProcessArchitecture!=Architecture.X64)throw new InvalidOperationException("closed lab DLL/profile required");
        if(Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true"||Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT")!="github-hosted")
            throw new InvalidOperationException("disposable hosted runner only");
        nint module=NativeLibrary.Load(args[0]);
        NativeLibrary.SetDllImportResolver(typeof(Native).Assembly,(name,_,_)=>name=="aivexus_brave_filter_prototype"?module:throw new DllNotFoundException(name));
        const string rules="||ads.example.net^$third-party,image,script\n@@||ads.example.net/essential.png$image,third-party";
        using var engine=Native.Open(rules);if(engine.IsInvalid)throw new InvalidOperationException("native fixture compile failed");
        ApplicationConfiguration.Initialize();
        using var lab=new Lab(engine,args[1]);Application.Run(lab);
        return lab.ExitCode;
    }
}
