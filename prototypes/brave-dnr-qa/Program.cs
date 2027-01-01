using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

sealed class ProfileProbe : Form {
    readonly WebView2 view = new(){ Dock=DockStyle.Fill };
    readonly string profile;
    internal int ExitCode=1;
    internal ProfileProbe(string directory){
        profile=directory;
        Text="DNR isolated inventory QA";Width=800;Height=500;Controls.Add(view);
        Shown+=async (_,_)=>{
            try{await Run();ExitCode=0;}
            catch(Exception e){Console.Error.WriteLine("DNR_PROFILE_PROBE_FAILURE "+e.GetType().Name);}
            finally{Close();}
        };
    }
    async Task Run(){
        string runtime=CoreWebView2Environment.GetAvailableBrowserVersionString();
        Console.WriteLine("DNR_RUNTIME "+runtime);
        if(string.IsNullOrEmpty(runtime))throw new InvalidOperationException();
        var options=new CoreWebView2EnvironmentOptions("--host-resolver-rules=\"MAP reader.example.com 127.0.0.1, MAP ads.example.net 127.0.0.1, MAP unrelated.example.org 127.0.0.1, MAP * ~NOTFOUND\" --no-proxy-server --disable-background-networking"){
            AreBrowserExtensionsEnabled=true // diagnostic-only isolated hosted profile
        };
        var env=await CoreWebView2Environment.CreateAsync(null,profile,options);
        await view.EnsureCoreWebView2Async(env);
        var c=view.CoreWebView2;
        c.Settings.AreDevToolsEnabled=false;c.Settings.AreHostObjectsAllowed=false;c.Settings.IsWebMessageEnabled=false;
        c.NewWindowRequested+=(_,e)=>e.Handled=true;
        c.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
        c.DownloadStarting+=(_,e)=>e.Cancel=true;
        c.NavigationStarting+=(_,e)=>e.Cancel=true;
        // Do not inspect individual extension names, IDs, contents or enabled states.
        // No extension installation/removal, no Navigate, no TLS server/trust.
        var installed=await c.Profile.GetBrowserExtensionsAsync();
        int count=installed.Count;
        bool inPrivate=c.Profile.IsInPrivateModeEnabled;
        string countLabel=count<=64?count.ToString():">64";
        Console.WriteLine($"DNR_PROFILE_DIAGNOSTIC count={countLabel} empty={count==0} inprivate={inPrivate}");
        if(count!=0||inPrivate){
            Console.WriteLine("DNR_PROFILE_PRECONDITION_REFUSED");
            throw new InvalidOperationException();
        }
        Console.WriteLine("DNR_PROFILE_PRECONDITION_PASS_NO_INSTALL");
    }
}
static class Program {
    [STAThread] static int Main(string[] args){
        if(args.Length!=1||!Path.IsPathFullyQualified(args[0])||Directory.Exists(args[0])||
            Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true"||Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT")!="github-hosted")
            throw new InvalidOperationException("new hosted disposable fixture profile only");
        ApplicationConfiguration.Initialize();using var lab=new ProfileProbe(args[0]);Application.Run(lab);return lab.ExitCode;
    }
}
