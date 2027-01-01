using AdsKill.Windows;

internal static class BookmarkNamesTests
{
    internal static void Run(Action<bool,string> verify)
    {
        const string first="https://example.net/read/1";
        const string second="https://example.net/read/2";
        string dir=Path.Combine(Path.GetTempPath(),"adskill-labels-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try {
            var path=Path.Combine(dir,"saved.txt");var titles=Path.Combine(dir,"labels");
            var catalog=new FavoriteCatalog(path,titles,Path.Combine(dir,"progress.json"));
            verify(catalog.Observe(first)is null&&catalog.ReadName(first)is null&&!Directory.Exists(titles),
                "optional name lookup cannot create a bookmark or metadata");
            verify(catalog.SaveOrRename(first,null,"")==FavoriteCatalog.Result.Saved&&
                catalog.SaveOrRename(second,null,"")==FavoriteCatalog.Result.Saved&&catalog.ReadName(first)is null,
                "ordinary existing bookmarks remain unnamed until explicit rename");
            string original=File.ReadAllText(path);
            var firstSeen=catalog.Observe(first)!;var secondSeen=catalog.Observe(second)!;
            verify(catalog.SaveOrRename(first,firstSeen,"  Épisode – Città 🙂  ")==FavoriteCatalog.Result.Saved&&
                catalog.SaveOrRename(second,secondSeen,"Autre chapitre")==FavoriteCatalog.Result.Saved&&
                new FavoriteCatalog(path,titles,Path.Combine(dir,"progress.json")).ReadName(first)=="Épisode – Città 🙂"&&
                catalog.ReadName(second)=="Autre chapitre"&&File.ReadAllText(path)==original,
                "individual names persist across restart and never alter original TXT");
            var current=catalog.Observe(first)!;
            verify(catalog.SaveOrRename(first,firstSeen,"stale rename")==FavoriteCatalog.Result.Stale&&
                catalog.ReadName(first)=="Épisode – Città 🙂",
                "a rename also rotates generation, stale editor does not overwrite the current name");
            verify(catalog.SaveOrRename(first,current,"Titolo\nURL")==FavoriteCatalog.Result.Invalid&&
                catalog.SaveOrRename(first,current,new string('x',121))==FavoriteCatalog.Result.Invalid&&
                catalog.SaveOrRename(first,current,"Titolo\u202E")==FavoriteCatalog.Result.Invalid&&
                catalog.SaveOrRename(first,current,"\U000E0001")==FavoriteCatalog.Result.Invalid&&
                catalog.SaveOrRename(first,current,"name\U000E0020")==FavoriteCatalog.Result.Invalid&&
                catalog.SaveOrRename(first,current,"\uD800")==FavoriteCatalog.Result.Invalid&&
                catalog.ReadName(first)=="Épisode – Città 🙂",
                "Unicode scalar format characters including supplementary U+E0001, invalid UTF16 and invalid names refused");
            verify(catalog.SaveOrRename(first,current,"")==FavoriteCatalog.Result.Saved&&
                catalog.ReadName(first)is null&&catalog.ReadName(second)=="Autre chapitre"&&File.ReadAllText(path)==original,
                "empty title restores default label without changing bookmark");
            var beforeRemove=catalog.Observe(first)!;
            verify(catalog.SaveOrRename(first,beforeRemove,"old name")==FavoriteCatalog.Result.Saved&&
                catalog.Remove(catalog.Observe(first)!)==FavoriteCatalog.Result.Removed&&catalog.ReadName(first)is null,
                "removed bookmark never displays old title");
            verify(catalog.SaveOrRename(first,null,"")==FavoriteCatalog.Result.Saved&&catalog.ReadName(first)is null&&
                catalog.ReadName(second)=="Autre chapitre"&&catalog.SaveOrRename(first,beforeRemove,"old name")==FavoriteCatalog.Result.Stale,
                "explicit re-add does not revive old title or change another site; stale revision rejected");
            verify(catalog.SaveOrRename(first+"?token=x",null,"bad")==FavoriteCatalog.Result.Invalid&&catalog.ReadName(first+"?token=x")is null,
                "title metadata does not admit sensitive or noncanonical address");
            verify(BookmarkNames.Normalize("AT&T")=="AT&T"&&BookmarkNames.Normalize("🙂")=="🙂",
                "literal ampersand and legitimate supplementary Unicode remain accepted");
            verify(BookmarkNames.CropTileLabel(new string('x',46)+"🙂tail")==new string('x',46)+"…"&&
                BookmarkNames.CropTileLabel(new string('x',45)+"🙂tail")==new string('x',45)+"🙂…",
                "Home tile truncation never splits a supplementary Unicode scalar");
        } finally {Directory.Delete(dir,true);}
    }
}
