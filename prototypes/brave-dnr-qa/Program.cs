using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Text.Json;

sealed class Lab : Form {
    readonly WebView2 view=new(){Dock=DockStyle.Fill};
    readonly string profile,extensionPath;
    readonly Dictionary<string,string> pages=new(){
        ["base"]="https://reader.example.com/qa/base",
        ["enabled"]="https://reader.example.com/qa/enabled",
        ["unrelated"]="https://unrelated.example.org/qa/unrelated",
        ["firstparty"]="https://ads.example.net/qa/firstparty",
        ["removed"]="https://reader.example.com/qa/removed"
    };
    string expected="";
    ulong navId;
    TaskCompletionSource<bool>? completion;
    internal int ExitCode=1;
    internal Lab(string path,string profileDir){
        extensionPath=path;profile=profileDir;
        Text="DNR isolated hosted QA";Width=800;Height=500;Controls.Add(view);
        Shown+=async (_,_)=>{
            try{await Run();ExitCode=0;}
            catch(Exception e){Console.Error.WriteLine("DNR_LAB_FAILURE "+e);}
            finally{Close();}
        };
    }
    static void Check(bool yes,string message){if(!yes)throw new InvalidOperationException(message);}
    async Task Page(string phase,bool expectBlock){
        var c=view.CoreWebView2;expected=pages[phase];navId=0;
        completion=new(TaskCreationOptions.RunContinuationsAsynchronously);
        c.Navigate(expected);
        Check(await completion.Task.WaitAsync(TimeSpan.FromSeconds(25)),"HTTPS navigation not verified for "+phase);
        // Only the closed fixture's invented status object. No request APIs,
        // headers/body, inspection of external pages or extension feedback.
        Dictionary<string,JsonElement>? state=null;var until=DateTime.UtcNow.AddSeconds(25);
        while(DateTime.UtcNow<until){
            Check(c.Source==expected,"fixture navigation changed");
            string raw=await c.ExecuteScriptAsync("JSON.stringify(window.qa||{})");
            var inner=JsonSerializer.Deserialize<string>(raw)??"{}";
            if(inner.Length>512)throw new InvalidOperationException("fixture state too large");
            state=JsonSerializer.Deserialize<Dictionary<string,JsonElement>>(inner);
            if(state!=null&&new[]{"adImage","adScript","exception","contentImage","contentScript","legitimate","adRan","contentRan"}.All(state.ContainsKey))break;
            await Task.Delay(50);
        }
        Check(state!=null&&state.Count==8,"fixture status incomplete "+phase);
        string Result(string k)=>state![k].GetString()??"";
        Check(Result("adImage")== (expectBlock?"error":"load") && Result("adScript")== (expectBlock?"error":"load")
            && state!["adRan"].GetBoolean()==!expectBlock,
            "DNR DOM ad outcome mismatch "+phase);
        foreach(var k in new[]{"exception","contentImage","contentScript","legitimate"})
            Check(Result(k)=="load","neutral/exception content did not load "+phase+" "+k);
        Check(state["contentRan"].GetBoolean(),"ordinary content script failed "+phase);
        Console.WriteLine($"DNR_DOM_PASS {phase} ads={(expectBlock?"blocked":"loaded")} exception=loaded legitimate=loaded content=loaded");
    }
    async Task Run(){
        string runtime=CoreWebView2Environment.GetAvailableBrowserVersionString();
        Console.WriteLine("DNR_RUNTIME "+runtime);
        Check(!string.IsNullOrEmpty(runtime),"preinstalled runtime required");
        var options=new CoreWebView2EnvironmentOptions("--host-resolver-rules=\"MAP reader.example.com 127.0.0.1, MAP ads.example.net 127.0.0.1, MAP unrelated.example.org 127.0.0.1, MAP * ~NOTFOUND\" --no-proxy-server --disable-background-networking"){
            AreBrowserExtensionsEnabled=true // ONLY isolated disposable hosted profile
        };
        var env=await CoreWebView2Environment.CreateAsync(null,profile,options);
        await view.EnsureCoreWebView2Async(env);
        var c=view.CoreWebView2;
        c.Settings.AreDevToolsEnabled=false;c.Settings.AreHostObjectsAllowed=false;c.Settings.IsWebMessageEnabled=false;
        c.NewWindowRequested+=(_,e)=>e.Handled=true;
        c.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
        c.DownloadStarting+=(_,e)=>e.Cancel=true;
        c.NavigationStarting+=(_,e)=>{
            if(e.Uri!=expected){e.Cancel=true;return;}
            navId=e.NavigationId;
        };
        c.NavigationCompleted+=(_,e)=>{
            if(navId!=0&&e.NavigationId==navId)
                completion?.TrySetResult(e.IsSuccess&&e.HttpStatusCode==200&&c.Source==expected);
        };
        // Intentionally NO WebResourceRequested, response interception, CDP,
        // extension feedback or authentication callback. Browser handles TLS.
        var installed=await c.Profile.GetBrowserExtensionsAsync();
        Check(installed.Count==0&&!c.Profile.IsInPrivateModeEnabled,"expected empty fresh ordinary fixture profile");
        Console.WriteLine("DNR_PROFILE_EMPTY");
        await Page("base",false);
        CoreWebView2BrowserExtension? added=null;
        try{
            added=await c.Profile.AddBrowserExtensionAsync(extensionPath);
            Check(added.Name=="AIVEXUS Static DNR QA"&&added.IsEnabled&&!string.IsNullOrEmpty(added.Id),"extension add/enable not confirmed");
            var inventory=await c.Profile.GetBrowserExtensionsAsync();
            Check(inventory.Count==1&&inventory[0].Id==added.Id&&inventory[0].IsEnabled,"extension inventory mismatch");
            Console.WriteLine("DNR_EXTENSION_ADDED_ENABLED_INVENTORY_ONE");
            // API add does not prove DNR rules were enforced. Observe actual DOM
            // and independently checked server traffic for each following phase.
            await Page("enabled",true);
            await Page("unrelated",false);
            await Page("firstparty",false);
            await added.RemoveAsync();added=null;
            Check((await c.Profile.GetBrowserExtensionsAsync()).Count==0,"extension removal not verified");
            Console.WriteLine("DNR_EXTENSION_REMOVED_INVENTORY_EMPTY");
            await Page("removed",false);
            Console.WriteLine("DNR_LAB_DOM_ALL_PHASES_PASS");
        }finally{
            if(added!=null){
                await added.RemoveAsync();
                Check((await c.Profile.GetBrowserExtensionsAsync()).Count==0,"cleanup removal not verified");
                Console.WriteLine("DNR_EXTENSION_CLEANUP_REMOVED");
            }
        }
    }
}
static class Program {
    [STAThread] static int Main(string[] args){
        if(args.Length!=2||!Path.IsPathFullyQualified(args[0])||!Path.IsPathFullyQualified(args[1])||
            !File.Exists(Path.Combine(args[0],"manifest.json"))||Directory.Exists(args[1])||
            Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true"||Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT")!="github-hosted")
            throw new InvalidOperationException("new hosted disposable fixture profile only");
        ApplicationConfiguration.Initialize();using var lab=new Lab(args[0],args[1]);Application.Run(lab);return lab.ExitCode;
    }
}
