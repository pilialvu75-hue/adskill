using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text;

sealed class GateException(string message):Exception(message) {}
sealed class Lab : Form {
    readonly WebView2 view=new(){Dock=DockStyle.Fill};
    readonly string profile,extensionPath,serverReceipt;
    readonly Dictionary<string,string> pages=new(){
        ["base"]="https://reader.example.com/qa/base",
        ["base_unrelated"]="https://unrelated.example.org/qa/base_unrelated",
        ["base_firstparty"]="https://ads.example.net/qa/base_firstparty",
        ["enabled"]="https://reader.example.com/qa/enabled",
        ["unrelated"]="https://unrelated.example.org/qa/unrelated",
        ["firstparty"]="https://ads.example.net/qa/firstparty",
        ["removed"]="https://reader.example.com/qa/removed",
        ["removed_unrelated"]="https://unrelated.example.org/qa/removed_unrelated",
        ["removed_firstparty"]="https://ads.example.net/qa/removed_firstparty"
    };
    string expected="";
    ulong navId;
    TaskCompletionSource<bool>? completion;
    internal int ExitCode=1;
    internal Lab(string path,string profileDir,string receipt){
        extensionPath=path;profile=profileDir;serverReceipt=receipt;
        Text="DNR isolated hosted QA";Width=800;Height=500;Controls.Add(view);
        Shown+=async (_,_)=>{
            try{await Run();ExitCode=0;}
            catch(Exception e){Console.Error.WriteLine("DNR_LAB_FAILURE "+(e is GateException?e.Message:e.GetType().Name+" HRESULT="+e.HResult));}
            finally{Close();}
        };
    }
    static void Check(bool yes,string message){if(!yes)throw new GateException(message);}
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
        await CheckServer(phase,expectBlock);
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
        Check(!c.Profile.IsInPrivateModeEnabled,"ordinary profile required");
        var baseline=await Snapshot();
        await Task.Delay(250);
        Check(Equal(baseline,await Snapshot()),"unstable initial inventory");
        string expectedId=ExpectedFixtureId(extensionPath);
        Check(!baseline.ContainsKey(expectedId),"fixture ID collision");
        Console.WriteLine($"DNR_BASELINE_INVENTORY count={baseline.Count} stable=true predicted_collision=false");
        foreach(var phase in new[]{"base","base_unrelated","base_firstparty"})await Page(phase,false);
        Check(Equal(baseline,await Snapshot()),"unstable inventory after baseline");
        Console.WriteLine("DNR_BASELINE_ALL_ROUTES_PASS");
        CoreWebView2BrowserExtension? own=null;
        try{
            var added=await c.Profile.AddBrowserExtensionAsync(extensionPath);
            // Never remove or touch a baseline identity even on failure. If the
            // proprietary runtime differs from the predicted path ID, stop.
            Check(added.Id==expectedId&&!baseline.ContainsKey(added.Id),"unexpected installed identity");
            own=added;
            Check(added.Name=="AIVEXUS Static DNR QA"&&added.IsEnabled,"extension add/enable not confirmed");
            var active=new Dictionary<string,bool>(baseline,StringComparer.Ordinal){{expectedId,true}};
            Check(Equal(active,await Snapshot()),"extension delta mismatch");
            Console.WriteLine("DNR_EXTENSION_ADDED_ENABLED_EXACT_DELTA");
            await Page("enabled",true);
            await Page("unrelated",false);
            await Page("firstparty",false);
            Check(Equal(active,await Snapshot()),"inventory changed while active");
            await own.RemoveAsync();own=null;
            Check(Equal(baseline,await Snapshot()),"baseline inventory not restored");
            Console.WriteLine("DNR_EXTENSION_REMOVED_BASELINE_RESTORED");
            foreach(var phase in new[]{"removed","removed_unrelated","removed_firstparty"})await Page(phase,false);
            Check(Equal(baseline,await Snapshot()),"inventory changed after restoration");
            Console.WriteLine("DNR_LAB_DOM_ALL_PHASES_PASS");
        }finally{
            if(own!=null){
                // Only the confirmed unique fixture object; never a baseline ID.
                Check(own.Id==expectedId&&!baseline.ContainsKey(own.Id),"cleanup identity mismatch");
                await own.RemoveAsync();
                Check(Equal(baseline,await Snapshot()),"cleanup baseline not restored");
                Console.WriteLine("DNR_EXTENSION_CLEANUP_REMOVED");
            }
        }
    }
    async Task<Dictionary<string,bool>> Snapshot(){
        var values=await view.CoreWebView2.Profile.GetBrowserExtensionsAsync();
        Check(values.Count<=64,"inventory exceeds bound");
        Dictionary<string,bool> result=new(StringComparer.Ordinal);
        foreach(var value in values){
            Check(value.Id.Length==32 && value.Id.All(ch=>ch>='a'&&ch<='p'),"unrecognized ID form");
            Check(result.TryAdd(value.Id,value.IsEnabled),"duplicate ID");
        }
        return result;
    }
    static bool Equal(Dictionary<string,bool> a,Dictionary<string,bool> b)=>a.Count==b.Count&&a.All(x=>b.TryGetValue(x.Key,out bool enabled)&&enabled==x.Value);
    static string ExpectedFixtureId(string directory){
        // Independently implemented from Chromium 131.0.6778.86
        // components/crx_file/id_util.cc GenerateIdForPath; no key generation.
        string path=Path.GetFullPath(directory);
        Check(path.Length>=3&&char.IsAsciiLetter(path[0])&&path[1]==':'&&path[2]=='\\'&&
            !path.EndsWith('\\')&&path==directory,"canonical drive-rooted fixture path required");
        path=char.ToUpperInvariant(path[0])+path[1..];
        byte[] hash=SHA256.HashData(Encoding.Unicode.GetBytes(path));
        var result=new StringBuilder(32);
        foreach(byte b in hash.Take(16)){result.Append((char)('a'+(b>>4)));result.Append((char)('a'+(b&15)));}
        return result.ToString();
    }
    async Task CheckServer(string phase,bool expectBlock){
        var until=DateTime.UtcNow.AddSeconds(5);
        var required=new[]{"document","exception","content_image","content_script","legitimate","media"}
            .Concat(expectBlock?Array.Empty<string>():new[]{"ad_image","ad_script"})
            .Select(k=>"DNR_SERVER "+phase+" "+k).ToArray();
        while(DateTime.UtcNow<until){
            using var stream=new FileStream(serverReceipt,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);
            Check(stream.Length<=16384,"fixture receipt exceeds bound");
            using var reader=new StreamReader(stream);
            string[] lines=(await reader.ReadToEndAsync()).Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
            Check(!lines.Contains("DNR_UNAPPROVED_REQUEST"),"unapproved request");
            if(expectBlock)Check(!lines.Contains("DNR_SERVER "+phase+" ad_image")&&!lines.Contains("DNR_SERVER "+phase+" ad_script"),"unexpected ad network hit");
            if(required.All(k=>lines.Contains(k)))return;
            await Task.Delay(100);
        }
        throw new GateException("closed TLS receipt incomplete");

    }
}
static class Program {
    [STAThread] static int Main(string[] args){
        if(args.Length!=3||!Path.IsPathFullyQualified(args[0])||!Path.IsPathFullyQualified(args[1])||!Path.IsPathFullyQualified(args[2])||!File.Exists(args[2])||
            !File.Exists(Path.Combine(args[0],"manifest.json"))||Directory.Exists(args[1])||
            Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true"||Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT")!="github-hosted")
            throw new InvalidOperationException("new hosted disposable fixture profile only");
        ApplicationConfiguration.Initialize();using var lab=new Lab(args[0],args[1],args[2]);Application.Run(lab);return lab.ExitCode;
    }
}
