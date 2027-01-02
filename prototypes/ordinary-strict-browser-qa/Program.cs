using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Text;
using System.Security.Cryptography;
using System.Text.Json;

sealed class GateException(string message):Exception(message){}
sealed class Lab(string ordinaryDir,string strictDir,string extensionDir,string receipt):Form{
    readonly WebView2 ordinary=new(){Dock=DockStyle.Fill};
    readonly WebView2 strict=new(){Dock=DockStyle.Fill,Visible=false};
    const string A="https://reader.example.com", B="https://identity.example.net", C="https://end.example.org";
    static readonly HashSet<string> ordinaryPages=new(StringComparer.Ordinal){
        A+"/baseline",A+"/restored",A+"/start",B+"/login?state=synthetic",B+"/verify",
        C+"/callback?state=synthetic",A+"/home",C+"/link",A+"/check",A+"/js-start",C+"/js-end"
    };
    static string RouteLabel(string source)=>source switch{
        A+"/baseline"=>"baseline",A+"/restored"=>"restored",A+"/start"=>"start",B+"/login?state=synthetic"=>"login",
        B+"/verify"=>"verify",C+"/callback?state=synthetic"=>"callback",A+"/home"=>"home",C+"/link"=>"link",
        A+"/check"=>"check",A+"/js-start"=>"js_start",C+"/js-end"=>"js_end",_=>"unknown"
    }; 
    static readonly HashSet<string> ordinaryFrames=new(StringComparer.Ordinal){C+"/fixture/legit-frame",C+"/fixture/ad-frame"};
    static readonly HashSet<string> strictPages=new(StringComparer.Ordinal){A+"/strict-check",A+"/strict-start"};
    static readonly Dictionary<string,string> unsafePages=new(StringComparer.Ordinal){
        ["http://end.example.org:18080/unsafe"]="http",["https://127.0.0.1/"]="private",
        ["file:///C:/never-open-synthetic-fixture.txt"]="file",["mailto:qa@example.invalid"]="external"
    };
    readonly HashSet<string> unsafeDenied=new(StringComparer.Ordinal);
    bool ordinaryPopup,strictPopup,strictRedirectDenied,strictFrameDenied;
    internal int ExitCode=1;
    static void Check(bool yes,string message){if(!yes)throw new GateException(message);}
    static CoreWebView2EnvironmentOptions Options(bool extensions)=>new("--host-resolver-rules=\"MAP reader.example.com 127.0.0.1, MAP identity.example.net 127.0.0.1, MAP end.example.org 127.0.0.1, MAP * ~NOTFOUND\" --no-proxy-server --disable-background-networking"){
        AreBrowserExtensionsEnabled=extensions
    };
    static void NoHostPrivilege(CoreWebView2 c){
        c.Settings.AreDevToolsEnabled=false;c.Settings.AreHostObjectsAllowed=false;c.Settings.IsWebMessageEnabled=false;
        c.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
        c.DownloadStarting+=(_,e)=>e.Cancel=true;
        c.LaunchingExternalUriScheme+=(_,e)=>e.Cancel=true;
        Check(!c.Settings.AreDevToolsEnabled&&!c.Settings.AreHostObjectsAllowed&&!c.Settings.IsWebMessageEnabled,"host privilege state");
    }
    static async Task Page(CoreWebView2 c,string target,Action action,bool history=false){
        var done=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Completed(object? s,CoreWebView2NavigationCompletedEventArgs e){
            if(c.Source==target)done.TrySetResult(e.IsSuccess&&(history||e.HttpStatusCode is >=200 and <300));
        }
        c.NavigationCompleted+=Completed;
        try{action();Check(await done.Task.WaitAsync(TimeSpan.FromSeconds(20)),"exact document completion");}
        finally{c.NavigationCompleted-=Completed;}
    }
    async Task<string[]> Lines(){
        using var stream=new FileStream(receipt,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);
        Check(stream.Length<=32768,"wire receipt cap");
        using var reader=new StreamReader(stream);
        return (await reader.ReadToEndAsync()).Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
    }
    async Task<int> Wire(string route)=>(await Lines()).Count(x=>x=="LANE_WIRE "+route+" GET"||x=="LANE_WIRE "+route+" POST");
    async Task AwaitWire(string marker){
        var until=DateTime.UtcNow.AddSeconds(5);
        while(DateTime.UtcNow<until){if((await Lines()).Contains(marker))return;await Task.Delay(50);}
        throw new GateException("missing finite wire marker");
    }
    async Task AdDom(CoreWebView2 c,bool blocked,int adFrameHits,int adScriptHits,int legitFrameMinimum,int legitScriptMinimum){
        var until=DateTime.UtcNow.AddSeconds(10);
        bool dom=false;
        while(DateTime.UtcNow<until){
            var value=await c.ExecuteScriptAsync("JSON.stringify(window.qa||{})");
            var inner=JsonSerializer.Deserialize<string>(value)??"{}";
            if(inner.Length>512)throw new GateException("synthetic DOM cap");
            var map=JsonSerializer.Deserialize<Dictionary<string,JsonElement>>(inner);
            if(map!=null&&map.Count==4&&map["legitFrame"].GetBoolean()&&map["legitScript"].GetString()=="ran"&&
                map["adFrame"].GetBoolean()==!blocked&&map["adScript"].GetString()==(blocked?"error":"ran")){
                dom=true;break;
            }
            await Task.Delay(50);
        }
        Check(dom,"targeted DNR DOM outcome");
        Check(await Wire("ad_frame")==adFrameHits&&await Wire("ad_script")==adScriptHits&&
            await Wire("legit_frame")>=legitFrameMinimum&&await Wire("legit_script")>=legitScriptMinimum,
            "targeted DNR wire outcome");
        Console.WriteLine("LANE_DNR_DOM "+(blocked?"blocked":"allowed")+" legitimate=loaded");
    }
    async Task<Dictionary<string,bool>> Snapshot(CoreWebView2 c){
        var values=await c.Profile.GetBrowserExtensionsAsync();
        Check(values.Count<=64,"inventory cap");
        var result=new Dictionary<string,bool>(StringComparer.Ordinal);
        foreach(var value in values){Check(value.Id.Length==32&&value.Id.All(ch=>ch>='a'&&ch<='p'),"unrecognized ID");Check(result.TryAdd(value.Id,value.IsEnabled),"duplicate ID");}
        return result;
    }
    static bool Equal(Dictionary<string,bool> a,Dictionary<string,bool> b)=>a.Count==b.Count&&a.All(x=>b.TryGetValue(x.Key,out bool enabled)&&enabled==x.Value);
    static string ExpectedId(string directory){
        // Chromium 131 GenerateIdForPath, checked against actual returned id.
        string path=Path.GetFullPath(directory);
        Check(path.Length>=3&&char.IsAsciiLetter(path[0])&&path[1]==':'&&path[2]=='\\'&&!path.EndsWith('\\')&&path==directory,"canonical fixture path");
        path=char.ToUpperInvariant(path[0])+path[1..];
        byte[] hash=SHA256.HashData(Encoding.Unicode.GetBytes(path));
        var result=new StringBuilder(32);
        foreach(byte b in hash.Take(16)){result.Append((char)('a'+(b>>4)));result.Append((char)('a'+(b&15)));}
        return result.ToString();
    }
    async Task Run(){
        Console.WriteLine("LANE_RUNTIME "+CoreWebView2Environment.GetAvailableBrowserVersionString());
        var ordinaryEnv=await CoreWebView2Environment.CreateAsync(null,ordinaryDir,Options(true));
        await ordinary.EnsureCoreWebView2Async(ordinaryEnv);
        var c=ordinary.CoreWebView2;NoHostPrivilege(c);
        Check(!c.Profile.IsInPrivateModeEnabled,"ordinary profile required");
        // Only these reserved fixture URLs in this lab; a real browser URL
        // validation policy is a separate product concern. Ordinary document
        // transport rejects unsafe URI shapes independently, without origin
        // pinning or main/frame metadata. Targeted ads remain engine DNR.
        c.NavigationStarting+=(_,e)=>{
            if(ordinaryPages.Contains(e.Uri)){
                Console.WriteLine("LANE_ORDINARY_START "+RouteLabel(e.Uri)+" redirect="+(e.IsRedirected?1:0));
                return;
            }
            if(unsafePages.TryGetValue(e.Uri,out var kind)){unsafeDenied.Add(kind);Console.WriteLine("LANE_UNSAFE_DENIED "+kind);}
            e.Cancel=true;
        };
        c.NavigationCompleted+=(_,e)=>Console.WriteLine("LANE_ORDINARY_COMPLETE "+RouteLabel(c.Source)+" success="+(e.IsSuccess?1:0)+" http2xx="+(e.HttpStatusCode is >=200 and <300?1:0));
        c.FrameNavigationStarting+=(_,e)=>{if(!ordinaryFrames.Contains(e.Uri)&&e.Uri!="about:blank")e.Cancel=true;};
        c.NewWindowRequested+=(_,e)=>{e.Handled=true;if(e.Uri==C+"/popup"){ordinaryPopup=true;Console.WriteLine("LANE_ORDINARY_POPUP_DENIED");}};
        c.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.Document,CoreWebView2WebResourceRequestSourceKinds.All);
        c.WebResourceRequested+=(_,e)=>{
            // Ordinary public HTTPS fixture documents and legitimate frames
            // share this safety-only gate. No origin, headers or source-kind
            // attribution needed; do not let an unsafe URI reach the wire
            // before NavigationStarting has finished.
            if(ordinaryPages.Contains(e.Request.Uri)||ordinaryFrames.Contains(e.Request.Uri))return;
            if(unsafePages.TryGetValue(e.Request.Uri,out var kind))Console.WriteLine("LANE_ORDINARY_TRANSPORT_DENIED "+kind);
            e.Response=ordinaryEnv.CreateWebResourceResponse(null,403,"Denied","Content-Type: text/plain\r\nCache-Control: no-store\r\n");
        };
        var baseline=await Snapshot(c);await Task.Delay(250);
        Check(Equal(baseline,await Snapshot(c)),"unstable baseline inventory");
        string expectedId=ExpectedId(extensionDir);Check(!baseline.ContainsKey(expectedId),"fixture ID collision");
        await Page(c,A+"/baseline",()=>c.Navigate(A+"/baseline"));
        await AdDom(c,false,1,1,1,1);
        Check(Equal(baseline,await Snapshot(c)),"baseline inventory changed");
        CoreWebView2BrowserExtension? own=null;
        try{
            var added=await c.Profile.AddBrowserExtensionAsync(extensionDir);
            Check(added.Id==expectedId&&!baseline.ContainsKey(added.Id),"unexpected fixture identity");own=added;
            Check(added.Name=="AIVEXUS Ordinary Targeted DNR QA"&&added.IsEnabled,"fixture extension not enabled");
            var active=new Dictionary<string,bool>(baseline,StringComparer.Ordinal){{expectedId,true}};
            Check(Equal(active,await Snapshot(c)),"extension delta mismatch");
            Console.WriteLine("LANE_ORDINARY_EXTENSION_ADDED");
            await Page(c,B+"/login?state=synthetic",()=>c.Navigate(A+"/start"));
            await Page(c,A+"/home",()=>{_ = c.ExecuteScriptAsync("document.getElementById('submit').form.requestSubmit()");});
            foreach(var m in new[]{"LANE_WIRE start GET","LANE_WIRE login GET","LANE_WIRE verify POST","LANE_WIRE callback GET","LANE_WIRE home GET"})await AwaitWire(m);
            await AdDom(c,true,1,1,2,2);
            Check(ordinaryPopup&&await Wire("popup")==0,"ordinary popup not blocked");
            Console.WriteLine("LANE_ORDINARY_AUTH_SHAPED_PASS");
            await Page(c,C+"/link",()=>{_ = c.ExecuteScriptAsync("document.getElementById('next').click()");});
            Check(c.CanGoBack,"ordinary back unavailable");
            await Page(c,A+"/home",c.GoBack,history:true);
            Check(await Wire("ad_frame")==1&&await Wire("ad_script")==1,"history ad egress");
            Check(c.CanGoForward,"ordinary forward unavailable");
            await Page(c,C+"/link",c.GoForward,history:true);
            Console.WriteLine("LANE_ORDINARY_LINK_HISTORY_PASS");
            await Page(c,A+"/check",()=>c.Navigate(A+"/check"));
            Check(await c.ExecuteScriptAsync("localStorage.getItem('qa_ordinary')==='1'")=="true","ordinary local state unavailable");
            await AwaitWire("LANE_COOKIE check present=1");
            await Page(c,C+"/js-end",()=>c.Navigate(A+"/js-start"));
            Console.WriteLine("LANE_ORDINARY_SCRIPT_PASS");
            foreach(var entry in unsafePages){
                try{c.Navigate(entry.Key);}
                catch(Exception ex) when(ex is ArgumentException or System.Runtime.InteropServices.COMException){
                    if(c.Source!=C+"/js-end")throw;
                    unsafeDenied.Add(entry.Value);Console.WriteLine("LANE_UNSAFE_DENIED "+entry.Value);
                }
                var until=DateTime.UtcNow.AddSeconds(5);
                while(!unsafeDenied.Contains(entry.Value)&&DateTime.UtcNow<until)await Task.Delay(50);
                Check(unsafeDenied.Contains(entry.Value),"unsafe navigation event unavailable");
                Check(c.Source==C+"/js-end","unsafe destination committed");
            }
            Check(Equal(active,await Snapshot(c)),"extension inventory changed");
            // New environment and separate user data dir, InPrivate strict profile.
            ordinary.Visible=false;strict.Visible=true;strict.BringToFront();
            var strictEnv=await CoreWebView2Environment.CreateAsync(null,strictDir,Options(false));
            var strictOptions=strictEnv.CreateCoreWebView2ControllerOptions();
            strictOptions.ProfileName="StrictFixture";strictOptions.IsInPrivateModeEnabled=true;
            await strict.EnsureCoreWebView2Async(strictEnv,strictOptions);
            var d=strict.CoreWebView2;NoHostPrivilege(d);
            Check(d.Profile.IsInPrivateModeEnabled&&d.Profile.ProfileName=="StrictFixture"&&
                Path.GetFullPath(ordinaryDir)!=Path.GetFullPath(strictDir),"profile separation");
            d.NavigationStarting+=(_,e)=>{if(!strictPages.Contains(e.Uri)){
                if(e.Uri==B+"/strict-denied")strictRedirectDenied=true;e.Cancel=true;}};
            d.FrameNavigationStarting+=(_,e)=>{if(e.Uri==B+"/strict-child")strictFrameDenied=true;e.Cancel=true;};
            d.NewWindowRequested+=(_,e)=>{e.Handled=true;if(e.Uri==B+"/strict-popup")strictPopup=true;};
            d.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.Document,CoreWebView2WebResourceRequestSourceKinds.All);
            d.WebResourceRequested+=(_,e)=>{
                // Strict independent transport lane: allow exact fixture
                // documents only, deny every other request locally.
                if(strictPages.Contains(e.Request.Uri)&&e.Request.Method=="GET")return;
                if(e.Request.Uri==B+"/strict-child")strictFrameDenied=true;
                e.Response=strictEnv.CreateWebResourceResponse(null,403,"Denied","Content-Type: text/plain\r\nCache-Control: no-store\r\n");
            };
            await Page(d,A+"/strict-check",()=>d.Navigate(A+"/strict-check"));
            Check(await d.ExecuteScriptAsync("localStorage.getItem('qa_ordinary')===null")=="true","strict inherited ordinary local state");
            await AwaitWire("LANE_COOKIE strict_check present=0");
            var strictUntil=DateTime.UtcNow.AddSeconds(5);
            while((!strictFrameDenied||!strictPopup)&&DateTime.UtcNow<strictUntil)await Task.Delay(50);
            Check(strictFrameDenied&&strictPopup,"strict child/popup not exercised");
            d.Navigate(A+"/strict-start");
            strictUntil=DateTime.UtcNow.AddSeconds(5);
            while(!strictRedirectDenied&&DateTime.UtcNow<strictUntil)await Task.Delay(50);
            Check(strictRedirectDenied&&await Wire("strict_start")==1&&await Wire("strict_denied")==0&&
                await Wire("strict_child")==0&&await Wire("strict_popup")==0,"strict zero-wire boundary");
            Console.WriteLine("LANE_STRICT_ZERO_WIRE_PROFILE_PASS");
            strict.Dispose();ordinary.Visible=true;ordinary.BringToFront();
            Check(Equal(active,await Snapshot(c)),"ordinary inventory changed by strict lane");
            await own.RemoveAsync();own=null;
            Check(Equal(baseline,await Snapshot(c)),"baseline inventory not restored");
            await Page(c,A+"/restored",()=>c.Navigate(A+"/restored"));
            await AdDom(c,false,2,2,3,3);
            Check(Equal(baseline,await Snapshot(c)),"restored inventory changed");
            Console.WriteLine("LANE_EXTENSION_REMOVED_RESTORED_PASS");
            Console.WriteLine("LANE_LAB_PASS");
        }finally{
            if(own!=null){
                Check(own.Id==expectedId&&!baseline.ContainsKey(own.Id),"cleanup identity mismatch");
                await own.RemoveAsync();Check(Equal(baseline,await Snapshot(c)),"cleanup inventory mismatch");
                Console.WriteLine("LANE_EXTENSION_CLEANUP_CONFIRMED");
            }
        }
    }
    protected override async void OnShown(EventArgs e){
        base.OnShown(e);Text="Closed ordinary/strict browser QA";Width=800;Height=500;
        Controls.Add(ordinary);Controls.Add(strict);ordinary.BringToFront();
        try{await Run();ExitCode=0;}catch(Exception ex){Console.Error.WriteLine("LANE_LAB_FAILURE "+(ex is GateException?ex.Message:ex.GetType().Name));}finally{Close();}
    }
}
static class Program{
    [STAThread]static int Main(string[] args){
        if(args.Length!=4||!args.All(Path.IsPathFullyQualified)||Directory.Exists(args[0])||Directory.Exists(args[1])||
            !File.Exists(Path.Combine(args[2],"manifest.json"))||!File.Exists(args[3])||
            Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true"||Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT")!="github-hosted")return 2;
        ApplicationConfiguration.Initialize();using var lab=new Lab(args[0],args[1],args[2],args[3]);Application.Run(lab);return lab.ExitCode;
    }
}
