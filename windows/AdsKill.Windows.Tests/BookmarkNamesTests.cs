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
            var list=new SavedSites(path);var names=new BookmarkNames(path,titles);
            verify(!names.Set(first,"non salvato")&&names.Get(first)is null&&!Directory.Exists(titles),
                "optional name cannot create a bookmark or metadata");
            verify(list.Save(first)&&list.Save(second)&&names.Get(first)is null,
                "ordinary existing bookmarks remain unnamed until explicit rename");
            string original=File.ReadAllText(path);
            verify(names.Set(first,"  Épisode – Città 🙂  ")&&names.Set(second,"Autre chapitre")&&
                new BookmarkNames(path,titles).Get(first)=="Épisode – Città 🙂"&&names.Get(second)=="Autre chapitre"&&File.ReadAllText(path)==original,
                "individual names persist across restart and never alter original TXT");
            verify(!names.Set(first,"Titolo\nURL")&&!names.Set(first,new string('x',121))&&
                !names.Set(first,"Titolo\u202E")&&names.Get(first)=="Épisode – Città 🙂",
                "invalid names and invisible direction controls are refused without overwrite");
            verify(names.Set(first,"")&&names.Get(first)is null&&names.Get(second)=="Autre chapitre"&&File.ReadAllText(path)==original,
                "empty title restores default label without changing bookmark");
            verify(names.Set(first,"old name")&&list.Remove(first)&&names.Get(first)is null,
                "removed bookmark never displays old title");
            names.Clear(first);
            verify(list.Save(first)&&names.Get(first)is null&&names.Get(second)=="Autre chapitre",
                "explicit re-add after clearing does not revive old title or change another site");
            verify(!names.Set(first+"?token=x","bad")&&names.Get(first+"?token=x")is null,
                "title metadata does not admit sensitive or noncanonical address");
        } finally {Directory.Delete(dir,true);}
    }
}
