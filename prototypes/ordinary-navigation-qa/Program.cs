using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

sealed class GateException(string message):Exception(message){}
sealed class Lab(string profile,string receipt):Form {
    readonly WebView2 view=new(){Dock=DockStyle.Fill};
    static readonly Dictionary<string,string> routes=new(){
        ["start"]="https://reader.example.com/start",
        ["login"]="https://identity.example.net/login?state=synthetic",
        ["verify"]="https://identity.example.net/verify",
        ["callback"]="https://end.example.org/callback?state=synthetic",
        ["home"]="https://reader.example.com/home",
        ["link"]="https://end.example.org/link",
        ["js_start"]="https://identity.example.net/js-start",
        ["js_end"]="https://end.example.org/js-end",
        ["strict_start"]="https://reader.example.com/strict",
        ["strict_denied"]="https://identity.example.net/strict-final",
        ["popup"]="https://end.example.org/popup",
        ["unsafe"]="http://end.example.org:18080/unsafe"
    };
    string? pending;ulong? nav;
    bool strict,frameSeen,popupSeen,wireDenied,metadataMissing,history,unsafeSeen;
    string[] expected=[];int position;
    TaskCompletionSource<bool>? completion;
    readonly List<string> allowed=[];
    internal int ExitCode=1;
    static void Check(bool yes,string reason){if(!yes)throw new GateException(reason);}
    int Wire(string route)=>File.ReadAllLines(receipt).Count(line=>line=="NAV_WIRE "+route+" GET"||line=="NAV_WIRE "+route+" POST");
    string Name(string uri)=>routes.FirstOrDefault(x=>x.Value==uri).Key??"unknown";
    static string Header(CoreWebView2HttpRequestHeaders h,string key)=>h.Contains(key)?h.GetHeader(key):"";
    async Task Begin(string[] sequence,Action action){
        expected=sequence;position=0;pending=null;nav=null;metadataMissing=false;wireDenied=false;allowed.Clear();
        completion=new(TaskCreationOptions.RunContinuationsAsynchronously);
        action();
        Check(await completion.Task.WaitAsync(TimeSpan.FromSeconds(20)),"document completion/metadata");
        Check(!metadataMissing&&!wireDenied&&position==sequence.Length&&allowed.SequenceEqual(sequence),"exact transport sequence");
        Console.WriteLine("NAV_PHASE_PASS "+sequence[^1]);
    }
    void Start(CoreWebView2 c,CoreWebView2NavigationStartingEventArgs e){
        string name=Name(e.Uri);
        if(strict&&name=="strict_denied"){e.Cancel=true;pending=null;return;}
        if(name=="unsafe"){unsafeSeen=true;Console.WriteLine("NAV_UNSAFE_BLOCKED");e.Cancel=true;pending=null;return;}
        if(name=="popup"||position>=expected.Length||name!=expected[position]){
            e.Cancel=true;pending=null;return;
        }
        // Every redirect in one HTTP chain preserves NavigationId; the synthetic
        // script phase intentionally starts a new nonredirected document.
        if(nav is not null&& e.IsRedirected && nav!=e.NavigationId){e.Cancel=true;pending=null;return;}
        if(nav is not null&&!e.IsRedirected&&name!="js_end"){e.Cancel=true;pending=null;return;}
        nav=e.NavigationId;pending=name;position++;
        Console.WriteLine("NAV_START "+name+" redirect="+(e.IsRedirected?1:0)+" gesture="+(e.IsUserInitiated?1:0));
    }
    void Request(CoreWebView2Environment env,CoreWebView2WebResourceRequestedEventArgs e){
        string name=Name(e.Request.Uri);bool dest=false,mode=false,source=false;
        try{
            dest=Header(e.Request.Headers,"Sec-Fetch-Dest")=="document";
            mode=Header(e.Request.Headers,"Sec-Fetch-Mode")=="navigate";
            source=e.RequestedSourceKind==CoreWebView2WebResourceRequestSourceKinds.Document;
        }catch{}
        bool exact=name==pending&&name!="unknown";
        if(name=="link"&&!exact){ // deliberately sampled same-URI child only
            Console.WriteLine("NAV_CHILD_REQUEST top="+(dest?1:0)+" mode="+(mode?1:0)+" source="+(source?1:0));
        }
        if(exact&&(!dest||!mode||!source)){metadataMissing=true;Console.WriteLine("NAV_METADATA_UNAVAILABLE "+name+" dest="+(dest?1:0)+" mode="+(mode?1:0)+" source="+(source?1:0));}
        if(exact&&dest&&mode&&source&&e.Request.Method==(name=="verify"?"POST":"GET")){
            pending=null;allowed.Add(name);Console.WriteLine("NAV_ADMITTED "+name);return;
        }
        if(exact||name=="start"||name=="login"||name=="verify"||name=="callback"||name=="home"||name=="js_start"||name=="js_end")wireDenied=true;
        e.Response=env.CreateWebResourceResponse(null,403,"Denied","Content-Type: text/plain\r\nCache-Control: no-store\r\n");
    }
    async Task Run(){
        string runtime=CoreWebView2Environment.GetAvailableBrowserVersionString();
        Console.WriteLine("NAV_RUNTIME "+runtime);
        var options=new CoreWebView2EnvironmentOptions("--host-resolver-rules=\"MAP reader.example.com 127.0.0.1, MAP identity.example.net 127.0.0.1, MAP end.example.org 127.0.0.1, MAP * ~NOTFOUND\" --no-proxy-server --disable-background-networking");
        var env=await CoreWebView2Environment.CreateAsync(null,profile,options);
        await view.EnsureCoreWebView2Async(env);var c=view.CoreWebView2;
        c.Settings.AreDevToolsEnabled=false;c.Settings.AreHostObjectsAllowed=false;c.Settings.IsWebMessageEnabled=false;
        c.NewWindowRequested+=(_,e)=>{e.Handled=true;if(Name(e.Uri)=="popup"){popupSeen=true;Console.WriteLine("NAV_POPUP_BLOCKED");}};
        c.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
        c.DownloadStarting+=(_,e)=>e.Cancel=true;
        c.FrameNavigationStarting+=(_,e)=>{
            // Lab-only observe exact known child through the independent request
            // gate; product frame denial remains untouched.
            if(Name(e.Uri)=="link"){frameSeen=true;Console.WriteLine("NAV_CHILD_EVENT");}
            else e.Cancel=true;
        };
        c.NavigationStarting+=(_,e)=>Start(c,e);
        c.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.Document,CoreWebView2WebResourceRequestSourceKinds.All);
        c.WebResourceRequested+=(_,e)=>Request(env,e);
        c.NavigationCompleted+=(_,e)=>{
            if(e.NavigationId!=nav||position!=expected.Length)return;
            if(Name(c.Source)!=expected[^1]||!e.IsSuccess||!history&&(e.HttpStatusCode<200||e.HttpStatusCode>=300)){completion?.TrySetResult(false);return;}
            completion?.TrySetResult(true);
        };
        await Begin(["start","login"],()=>c.Navigate(routes["start"]));
        // Closed fixture uses its own synthetic form submission through page
        // behavior, no actual credentials or body data; not proof of human intent.
        await Begin(["verify","callback","home"],()=>{_ = c.ExecuteScriptAsync("document.getElementById('submit').form.requestSubmit()");});
        var until=DateTime.UtcNow.AddSeconds(5);
        while((!popupSeen||!frameSeen)&&DateTime.UtcNow<until)await Task.Delay(50);
        Check(popupSeen&&frameSeen,"child/popup negatives not exercised");
        Check(Wire("link")==0&&Wire("popup")==0,"child or popup had wire egress before top-level target");
        await Begin(["link"],()=>{_ = c.ExecuteScriptAsync("document.getElementById('link').click()");});
        Check(Wire("link")==1&&c.CanGoBack,"top-level link or history back unavailable");
        // No-store may still be restored from cache. Exact native history must
        // not create a new outgoing document or borrow an unrelated receipt.
        history=true;expected=["home"];position=0;pending=null;nav=null;allowed.Clear();completion=new(TaskCreationOptions.RunContinuationsAsynchronously);
        c.GoBack();Check(await completion.Task.WaitAsync(TimeSpan.FromSeconds(15)),"history back failure");
        Check(Name(c.Source)=="home"&&Wire("link")==1,"history back identity or child egress");
        expected=["link"];position=0;pending=null;nav=null;allowed.Clear();completion=new(TaskCreationOptions.RunContinuationsAsynchronously);
        c.GoForward();Check(await completion.Task.WaitAsync(TimeSpan.FromSeconds(15)),"history forward failure");
        Check(Name(c.Source)=="link"&&Wire("link") is 1 or 2,"history forward identity");
        history=false;Console.WriteLine("NAV_HISTORY_PASS");
        _ = c.ExecuteScriptAsync("location.href='http://end.example.org:18080/unsafe'");
        var unsafeUntil=DateTime.UtcNow.AddSeconds(5);
        while(!unsafeSeen&&DateTime.UtcNow<unsafeUntil)await Task.Delay(50);
        Check(unsafeSeen,"unsafe path not exercised");
        await Begin(["js_start","js_end"],()=>c.Navigate(routes["js_start"]));
        // A separate strict phase retains original origin boundary.
        strict=true;expected=["strict_start"];position=0;pending=null;nav=null;allowed.Clear();completion=new(TaskCreationOptions.RunContinuationsAsynchronously);
        c.Navigate(routes["strict_start"]);await Task.Delay(1500);
        Check(allowed.SequenceEqual(new[]{"strict_start"})&&Wire("strict_denied")==0&&Wire("popup")==0,"strict redirect crossed boundary");
        Console.WriteLine("NAV_STRICT_SEPARATION_PASS");
        Console.WriteLine("NAV_LAB_PASS");
    }
    protected override async void OnShown(EventArgs e){
        base.OnShown(e);Text="Closed ordinary navigation capability";Width=800;Height=500;Controls.Add(view);
        try{await Run();ExitCode=0;}catch(Exception ex){Console.Error.WriteLine("NAV_LAB_FAILURE "+(ex is GateException?ex.Message:ex.GetType().Name));}finally{Close();}
    }
}
static class Program{
    [STAThread]static int Main(string[] args){if(args.Length!=2)return 2;ApplicationConfiguration.Initialize();using var lab=new Lab(args[0],args[1]);Application.Run(lab);return lab.ExitCode;}
}
