using AdsKill.Windows;

internal static class FavoriteProgressTests
{
    internal static void Run(Action<bool,string> verify)
    {
        const string first="https://manhuaplus.com/manga/demon-magic-emperor01/chapter-954/";
        const string second="https://manhuaplus.com/manga/demon-magic-emperor01/chapter-955/";
        const string third="https://manhuaplus.com/manga/demon-magic-emperor01/chapter-956/";
        const string other="https://manhuaplus.com/manga/other-magic-series/chapter-955/";
        string dir=Path.Combine(Path.GetTempPath(),"adskill-reading-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try {
            string saved=Path.Combine(dir,"saved.txt"), progress=Path.Combine(dir,"progress.json");
            var list=new SavedSites(saved);
            var store=new FavoriteProgress.Store(saved,progress);
            verify(list.Save(first)&&list.Save(other)&&store.Get(first) is null&&!File.Exists(progress),
                "reading progress is not inherited by a normal saved bookmark");
            var original=File.ReadAllText(saved);
            verify(FavoriteProgress.Next(first,second)&&FavoriteProgress.SameSeries(first,second)&&
                !FavoriteProgress.Next(first,other)&&!FavoriteProgress.SameSeries(first,other)&&
                !FavoriteProgress.Next(first,second.Replace("manhuaplus.com","www.manhuaplus.com"))&&
                !FavoriteProgress.Next(first,second+"?token=x")&&!FavoriteProgress.Next(first,first)&&
                !FavoriteProgress.Next(first,third.Replace("956","959"))&&
                FavoriteProgress.Next(first,third),
                "Android chapter grammar strict exact series/host and bounded next or single whole-chapter skip");
            var grant=store.Enable(first)!;
            verify(grant.Original==first&&grant.Last==first&&store.Get(other) is null,
                "explicit exact favorite progress consent starts at immutable original only");
            var session=new FavoriteProgress.Session(store,grant);
            verify(session.Begin(1,null,first,false,false,true,true),"explicit favorite open binds initial exact request");
            session.DocumentRequest(first,"GET",true);
            session.Content(1,first,false);session.Dom(1,first);
            verify(session.Complete(1,first,true,true)&&store.Get(first)==grant,
                "initial verified GET does not change original progress");
            verify(session.Begin(2,first,second,true,false,true,true),"foreground deliberate next chapter binds exact URI");
            session.DocumentRequest(second,"GET",true);
            session.Content(2,second,false);session.Dom(2,second);
            verify(session.Complete(2,second,true,true)&&new FavoriteProgress.Store(saved,progress).Get(first)?.Last==second&&
                File.ReadAllText(saved)==original&&store.AnchorFor(second)==first,
                "full exact GET on 954 to 955 stores local progress across reopen, original bookmark file unchanged");
            FavoriteProgress.Session Fresh() {
                var state=store.Get(first)!;var x=new FavoriteProgress.Session(store,state);
                verify(x.AttachExplicitCurrent(state.Last,true),"owner attaches exact current full committed chapter");
                return x;
            }
            var fail=Fresh();
            verify(!fail.Begin(3,second,other,true,false,true,true),"wrong series refuses and revokes lease");
            fail=Fresh();
            verify(!fail.Begin(4,second,third,false,false,true,true),"background or programmatic advance rejected");
            fail=Fresh();
            verify(!fail.Begin(5,second,third,true,true,true,true),"redirect cannot update progress");
            fail=Fresh();
            verify(!fail.Begin(6,second,third,true,false,true,false),"hidden tab cannot update progress");
            fail=Fresh();
            verify(fail.Begin(7,second,third,true,false,true,true),"partial fixture arms");
            fail.DocumentRequest(third,"GET",true);fail.Content(7,third,false);fail.Dom(7,third);
            verify(!fail.Complete(7,third,false,true)&&store.Get(first)?.Last==second,"incomplete or failed result never updates progress");
            fail=Fresh();
            verify(fail.Begin(8,second,third,true,false,true,true),"POST fixture arms");
            fail.DocumentRequest(third,"POST",true);fail.Content(8,third,false);fail.Dom(8,third);
            verify(!fail.Complete(8,third,true,true)&&store.Get(first)?.Last==second,"POST cannot update progress");
            fail=Fresh();
            verify(fail.Begin(9,second,third,true,false,true,true),"ambiguous frame fixture arms");
            fail.Child(third);fail.DocumentRequest(third,"GET",true);fail.Content(9,third,false);fail.Dom(9,third);
            verify(!fail.Complete(9,third,true,true)&&store.Get(first)?.Last==second,"same URI child cannot supply method proof");
            fail=Fresh();
            verify(fail.Begin(10,second,third,true,false,true,true),"duplicate request fixture arms");
            fail.DocumentRequest(third,"GET",true);fail.DocumentRequest(third,"GET",true);
            fail.Content(10,third,false);fail.Dom(10,third);
            verify(!fail.Complete(10,third,true,true)&&store.Get(first)?.Last==second,"ambiguous duplicate GET refused");
            fail=Fresh();
            verify(fail.Begin(11,second,third,true,false,true,true),"stale consent fixture arms");
            fail.DocumentRequest(third,"GET",true);fail.Content(11,third,false);fail.Dom(11,third);
            var reset=store.Reset(first)!;
            verify(reset.Last==first&&reset.Revision!=grant.Revision&&!fail.Complete(11,third,true,true)&&
                store.Get(first)==reset&&File.ReadAllText(saved)==original,
                "reset clears point and revokes pending lease while preserving original and consent");
            store.Disable(first);
            verify(store.Get(first) is null&&store.AnchorFor(second) is null&&File.ReadAllText(saved)==original,
                "disable clears progress, leaves ordinary bookmark intact");
            verify(store.Enable(first) is not null,"explicit regrant begins new identity");
            store.Disable(first);verify(list.Remove(first)&&list.Save(first)&&store.Get(first) is null,
                "removed and re-added bookmark cannot inherit disabled grant");
        } finally {Directory.Delete(dir,true);}
    }
}
