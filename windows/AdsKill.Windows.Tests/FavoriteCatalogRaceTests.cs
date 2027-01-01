using AdsKill.Windows;
using System.Diagnostics;
using System.Reflection;

// Real independent child processes, coordinated by temp-profile file barriers.
// No local user data, no production test switches, no arbitrary UI delays.
internal static class FavoriteCatalogRaceTests
{
    private const string Original="https://example.net/manga/demon-magic-emperor01/chapter-954/";
    private const string AddC="https://example.net/other/one";
    private const string AddD="https://example.net/other/two";
    private static FavoriteCatalog Catalog(string dir)=>new(Path.Combine(dir,"saved.txt"),
        Path.Combine(dir,"labels"),Path.Combine(dir,"progress.json"));
    private static string Flag(string dir,string name)=>Path.Combine(dir,name+".barrier");
    private static void Signal(string dir,string name)=>File.WriteAllText(Flag(dir,name),"ready");
    private static void Wait(string dir,string name)
    {
        var clock=Stopwatch.StartNew();
        while(!File.Exists(Flag(dir,name))) {
            if(clock.ElapsedMilliseconds>10000)throw new TimeoutException("Barrier timed out: "+name);
            Thread.Sleep(10);
        }
    }
    private static void Require(bool ok,string reason){if(!ok)throw new InvalidOperationException(reason);}
    internal static void Worker(string[] args)
    {
        Require(args.Length==3&&args[0]=="--favorite-catalog-race-worker","Unexpected test command");
        string dir=args[1],role=args[2];
        var catalog=Catalog(dir);
        switch(role){
            case "stale-A":
                var stale=catalog.Observe(Original)??throw new InvalidOperationException("Missing original");
                Require(catalog.TryProgress(stale,out var grant)&&grant is not null,"Missing original grant");
                Signal(dir,"observed");
                Wait(dir,"readded");
                Require(catalog.SaveOrRename(Original,stale,"revived name")==FavoriteCatalog.Result.Stale,
                    "Old observed generation renamed a re-added bookmark");
                Require(catalog.Remove(stale)==FavoriteCatalog.Result.Stale,
                    "Old observed generation deleted a re-added bookmark");
                Require(!catalog.ChangeProgress(stale,grant,FavoriteCatalog.ProgressAction.Reset,out _)&&
                    !catalog.ChangeProgress(stale,null,FavoriteCatalog.ProgressAction.Enable,out _),
                    "Old observed generation changed progress consent");
                return;
            case "replace-B":
                Wait(dir,"observed");
                var original=catalog.Observe(Original)??throw new InvalidOperationException("Missing original");
                Require(catalog.Remove(original)==FavoriteCatalog.Result.Removed,"Replacement removal refused");
                Require(catalog.SaveOrRename(Original,null,"")==FavoriteCatalog.Result.Saved,"Replacement add refused");
                Signal(dir,"readded");return;
            case "add-C":
            case "add-D":
                Signal(dir,role+"-ready");Wait(dir,"start-adds");
                string page=role=="add-C"?AddC:AddD;
                Require(catalog.SaveOrRename(page,null,role)==FavoriteCatalog.Result.Saved,
                    "Concurrent distinct add lost its transaction");return;
            default: throw new InvalidOperationException("Unknown test role");
        }
    }
    private static Process Start(string dir,string role)
    {
        var exe=Environment.ProcessPath??throw new InvalidOperationException("No process path");
        var command=new ProcessStartInfo(exe){UseShellExecute=false,RedirectStandardError=true,RedirectStandardOutput=true,CreateNoWindow=true};
        if(string.Equals(Path.GetFileNameWithoutExtension(exe),"dotnet",StringComparison.OrdinalIgnoreCase))
            command.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
        command.ArgumentList.Add("--favorite-catalog-race-worker");
        command.ArgumentList.Add(dir);command.ArgumentList.Add(role);
        return Process.Start(command)??throw new InvalidOperationException("Child not started");
    }
    private static void RequireExit(Process child)
    {
        if(!child.WaitForExit(15000))throw new TimeoutException("Catalog race child timed out");
        if(child.ExitCode!=0)throw new InvalidOperationException("Catalog race child failed: "+child.StandardError.ReadToEnd());
    }
    internal static void Run(Action<bool,string> verify)
    {
        string dir=Path.Combine(Path.GetTempPath(),"adskill-catalog-race-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var children=new List<Process>();
        try {
            var catalog=Catalog(dir);
            verify(catalog.SaveOrRename(Original,null,"original name")==FavoriteCatalog.Result.Saved,
                "catalog race creates one explicitly named original");
            var old=catalog.Observe(Original)!;
            verify(catalog.ChangeProgress(old,null,FavoriteCatalog.ProgressAction.Enable,out var grant)&&grant is not null,
                "catalog race original progress opt-in");
            children.Add(Start(dir,"stale-A"));children.Add(Start(dir,"replace-B"));
            RequireExit(children[0]);RequireExit(children[1]);
            var current=catalog.Observe(Original)!;
            verify(current.Revision!=old.Revision&&current.Name is null&&
                catalog.TryProgress(current,out var point)&&point is null&&catalog.ReadEntries().Count==1,
                "two processes: stale rename/remove/progress rejected after exact URL remove and re-add");
            children.Add(Start(dir,"add-C"));children.Add(Start(dir,"add-D"));
            Wait(dir,"add-C-ready");Wait(dir,"add-D-ready");Signal(dir,"start-adds");
            RequireExit(children[2]);RequireExit(children[3]);
            var pages=new SavedSites(Path.Combine(dir,"saved.txt")).Read();
            verify(pages.Count==3&&pages.Contains(Original)&&pages.Contains(AddC)&&pages.Contains(AddD)&&
                catalog.ReadName(AddC)=="add-C"&&catalog.ReadName(AddD)=="add-D"&&catalog.ReadName(Original)is null,
                "two simultaneous distinct adds persist both exact URLs and names in legacy TXT");
            var fresh=catalog.Observe(Original)!;
            verify(catalog.ChangeProgress(fresh,null,FavoriteCatalog.ProgressAction.Enable,out var freshGrant)&&freshGrant is not null,
                "manual marker fresh original grant");
            string next=Original.Replace("chapter-954","chapter-955");
            verify(!catalog.MarkAddress(old,grant!,next,out _),"manual marker rejects old bookmark generation");
            verify(catalog.MarkAddress(fresh,freshGrant!,next,out var manual)&&manual is {Manual:true}&&manual.Last==next&&
                catalog.TryProgress(fresh,out var actual)&&actual==manual&&
                !catalog.MarkAddress(fresh,freshGrant!,next,out _)&&
                new SavedSites(Path.Combine(dir,"saved.txt")).Read().Contains(Original)&&
                !new SavedSites(Path.Combine(dir,"saved.txt")).Read().Contains(next),
                "manual marker atomically checks snapshot, revision and original, no separate bookmark");
            // The chapter currently read can be far from the remembered
            // point. Resolve still offers the unique related original, but an
            // explicit separate save uses only the exact current URL.
            string far=Original.Replace("chapter-954","chapter-14");
            string later=Original.Replace("chapter-954","chapter-25");
            string after=Original.Replace("chapter-954","chapter-956");
            var related=catalog.Resolve(far);
            verify(related.Original==Original&&related.Saved==fresh&&!related.Ambiguous,
                "far chapter exposes unique related original without rebasing it");
            verify(catalog.SaveOrRename(far,null,"")==FavoriteCatalog.Result.Saved&&
                catalog.SaveOrRename(far,null,"not an overwrite")==FavoriteCatalog.Result.Stale&&
                catalog.TryProgress(fresh,out var oldPoint)&&oldPoint==manual,
                "explicit exact separate save never overwrites existing exact bookmark or prior grant");
            var farSnapshot=catalog.Observe(far)!;
            var exactFar=catalog.Resolve(far);
            verify(exactFar.Original==far&&exactFar.Saved==farSnapshot&&!exactFar.Ambiguous&&farSnapshot.Name is null&&
                catalog.TryProgress(farSnapshot,out var farAbsent)&&farAbsent is null,
                "current exact favorite wins, starts without implicit progress consent");
            verify(catalog.ChangeProgress(farSnapshot,null,FavoriteCatalog.ProgressAction.Enable,out var farGrant)&&
                farGrant is not null&&farGrant.Original==far&&farGrant.Last==far&&farGrant.Revision!=manual!.Revision,
                "explicit opt-in creates independent current-chapter grant");
            var ambiguous=catalog.Resolve(later);
            verify(ambiguous.Ambiguous&&ambiguous.Original==later&&ambiguous.Saved is null&&
                !catalog.MarkAddress(fresh,manual!,after,out _)&&
                catalog.Resolve(Original).Saved==fresh&&!catalog.Resolve(Original).Ambiguous,
                "multiple same-series grants make an unsaved chapter ambiguous; no silent manual mark, exact original wins");
            verify(catalog.SaveOrRename(later,null,"")==FavoriteCatalog.Result.Saved&&
                catalog.Resolve(later).Saved is not null&&!catalog.Resolve(later).Ambiguous&&
                catalog.TryProgress(fresh,out var priorStill)&&priorStill==manual&&
                catalog.TryProgress(farSnapshot,out var farStill)&&farStill==farGrant,
                "ambiguous current page can be saved as exact independent favorite without touching either prior grant");
            var laterSnapshot=catalog.Observe(later)!;
            verify(catalog.TryProgress(laterSnapshot,out var noLaterGrant)&&noLaterGrant is null&&
                catalog.Remove(laterSnapshot)==FavoriteCatalog.Result.Removed&&
                catalog.Remove(farSnapshot)==FavoriteCatalog.Result.Removed&&
                catalog.TryProgress(fresh,out var remaining)&&remaining==manual,
                "synthetic independent favorite cleanup leaves original progress unchanged");
            verify(catalog.ChangeProgress(fresh,manual,FavoriteCatalog.ProgressAction.Reset,out var reset)&&reset is {Manual:false}&&reset.Last==Original,
                "manual point reset reuses existing grant lifecycle");
            verify(catalog.SaveOrRename(next,null,"separate chapter")==FavoriteCatalog.Result.Saved&&
                !catalog.MarkAddress(fresh,reset!,next,out _),"manual marker refuses changed resolved anchor");
        } finally {
            foreach(var child in children) {
                try {if(!child.HasExited){child.Kill(entireProcessTree:true);child.WaitForExit(3000);}}
                finally {child.Dispose();}
            }
            Directory.Delete(dir,true);
        }
    }
}
