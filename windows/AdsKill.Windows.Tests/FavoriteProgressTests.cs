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
            // Observed physical class: 955 visibly loads after a denied renderer
            // attempt. The existing conservative lease is still revoked; retain
            // exact reason even if every later 955 event is successful. This is
            // diagnostic evidence, not proof this event happened on the ASUS.
            var diagnostic=new FavoriteProgress.Diagnostic();
            var state=store.Get(first)!;
            diagnostic.Start(FavoriteProgress.Stage.AttachRequested);
            var traced=new FavoriteProgress.Session(store,state,diagnostic);
            verify(traced.AttachExplicitCurrent(second,true),"diagnostic fixture attaches existing verified chapter");
            traced.Revoke(FavoriteProgress.Stage.DeniedBackground);
            traced.Revoke(FavoriteProgress.Stage.NativeNavigation);
            traced.Begin(21,second,third,true,false,true,true);
            traced.DocumentRequest(third,"GET",true);traced.Content(21,third,false);traced.Dom(21,third);
            verify(!traced.Complete(21,third,true,true)&&store.Get(first)==state&&
                diagnostic.Reason==FavoriteProgress.Stage.DeniedBackground&&
                diagnostic.Summary().Contains("Attached")&&!diagnostic.Summary().Contains("https")&&
                !diagnostic.Summary().Contains("chapter-")&&!diagnostic.Summary().Contains("GET "),
                "denied background attempt records first finite cause and later full chapter cannot advance revoked lease");
            diagnostic.Start(FavoriteProgress.Stage.ResumeRequested);
            traced=new FavoriteProgress.Session(store,state,diagnostic);
            verify(traced.Begin(22,null,second,false,false,true,true),"diagnostic resume fixture binds initial");
            traced.Content(22,second,false);traced.Dom(22,second);
            verify(!traced.Complete(22,second,true,true)&&diagnostic.Reason==FavoriteProgress.Stage.NoMatchingGet,
                "full document with absent exact request reports NoMatchingGet, no progress promotion");
            diagnostic.Start(FavoriteProgress.Stage.AttachRequested);
            traced=new FavoriteProgress.Session(store,state,diagnostic);
            verify(traced.AttachExplicitCurrent(second,true)&&traced.Begin(23,second,third,true,false,true,true),"diagnostic duplicate fixture arms");
            traced.DocumentRequest(third,"GET",true);traced.DocumentRequest(third,"GET",true);
            verify(!traced.Complete(23,third,true,true)&&diagnostic.Reason==FavoriteProgress.Stage.DuplicateGet,
                "duplicate exact document GET retains finite rejection reason");
            diagnostic.Start(FavoriteProgress.Stage.AttachRequested);
            for(int i=0;i<100;i++)diagnostic.Note(FavoriteProgress.Stage.CompletionNotBound);
            verify(diagnostic.Reason is null&&diagnostic.Summary().Split(" → ").Length==24,
                "diagnostic history is bounded and reset on explicit new attempt");
            // The browser may report only native SourceChanged for a same-
            // document route. Exact fragment continuation never writes progress.
            string hash=second+"#reader";
            FavoriteProgress.Session RouteSession() {
                diagnostic.Start(FavoriteProgress.Stage.AttachRequested);
                var x=new FavoriteProgress.Session(store,state,diagnostic);
                verify(x.AttachExplicitCurrent(second,true),"route fixture attaches exact verified current chapter");
                return x;
            }
            traced=RouteSession();
            verify(traced.SourceForNext(null,second,hash) is null&&
                traced.ObserveSameDocument(second,second,hash,true)&&traced.HasFragmentProof&&
                traced.SourceForNext(null,second,hash)==second&&store.Get(first)==state,
                "only actual exact same-document fragment evidence retains local lease, no advance");
            verify(traced.ObserveSameDocument(null,second,second+"#next",true)&&
                traced.SourceForNext(null,second,hash) is null&&
                traced.SourceForNext(null,"unsent draft",second+"#next") is null&&
                traced.ObserveSameDocument(null,second,second,true)&&
                traced.SourceForNext(null,second,second)==second&&store.Get(first)==state,
                "fragment change/removal stays same bare chapter, stale source and draft cannot bind");
            verify(!traced.Begin(24,second,third,false,false,true,true)&&
                diagnostic.Reason==FavoriteProgress.Stage.NoUserGesture&&store.Get(first)==state,
                "same-chapter fragment does not authorize background or programmatic advance");
            foreach(var pair in new[]{
                (second+"?reader=1#reader",FavoriteProgress.Stage.SameDocumentQuery),
                (third+"#reader",FavoriteProgress.Stage.SameDocumentPath),
                (second.Replace("manhuaplus.com","www.manhuaplus.com")+"#reader",FavoriteProgress.Stage.SameDocumentOrigin),
                (second.TrimEnd('/')+"#reader",FavoriteProgress.Stage.SameDocumentPath)
            }) {
                traced=RouteSession();
                verify(!traced.ObserveSameDocument(second,second,pair.Item1,true)&&diagnostic.Reason==pair.Item2&&
                    !traced.HasFragmentProof&&!traced.Begin(25,second,third,true,false,true,true)&&store.Get(first)==state,
                    "same-document path/query/origin change revokes lease, never promotes route");
            }
            traced=RouteSession();
            verify(!traced.ObserveSameDocument(second,second,hash,false)&&diagnostic.Reason==FavoriteProgress.Stage.Hidden,
                "background same-document fragment cannot retain lease");
            traced=RouteSession();
            verify(!traced.ObserveSameDocument(second,"unsent draft",hash,true)&&diagnostic.Reason==FavoriteProgress.Stage.SourceMismatch,
                "unsent address draft blocks fragment continuation");
            traced=RouteSession();
            verify(traced.ObserveSameDocument(second,second,hash,true)&&
                traced.Begin(26,traced.SourceForNext(null,second,hash),third,true,false,true,true),
                "fragment local lease binds a real deliberate next document");
            traced.DocumentRequest(third,"GET",true);traced.Content(26,third,false);traced.Dom(26,third);
            verify(!traced.Complete(26,third,false,true)&&store.Get(first)==state,
                "fragment eligibility still cannot advance incomplete next document");
            // The observed next whole-chapter path is only a volatile
            // candidate. A later exact user-initiated document receipt
            // must still satisfy every existing GET/content/DOM/full gate.
            string candidateSaved=Path.Combine(dir,"candidate-saved.txt"),candidatePoint=Path.Combine(dir,"candidate-progress.json");
            var candidateList=new SavedSites(candidateSaved);
            verify(candidateList.Save(first)&&candidateList.Save(other),"candidate fixture separate originals");
            var candidateStore=new FavoriteProgress.Store(candidateSaved,candidatePoint);
            var candidateGrant=candidateStore.Enable(first)!;
            var independentGrant=candidateStore.Enable(other)!;
            string candidateOriginalFile=File.ReadAllText(candidateSaved);
            verify(candidateStore.Get(first)==candidateGrant&&candidateStore.Get(other)==independentGrant&&
                candidateGrant.Original==first&&candidateGrant.Last==first&&independentGrant.Original==other&&
                independentGrant.Last==other&&candidateGrant.Revision!=independentGrant.Revision,
                "multiple independent reading grants retain exact original, last and revisions");
            var candidateDiagnostic=new FavoriteProgress.Diagnostic();
            FavoriteProgress.Session Candidate() {
                candidateDiagnostic.Start(FavoriteProgress.Stage.AttachRequested);
                var x=new FavoriteProgress.Session(candidateStore,candidateGrant,candidateDiagnostic);
                verify(x.AttachExplicitCurrent(first,true)&&
                    x.ObserveSameDocument(first,first,second,true,nowMs:1000)&&x.HasRouteCandidate&&
                    candidateStore.Get(first)==candidateGrant,
                    "exact 954 to 955 same-document path only nominates inert candidate");
                return x;
            }
            var candidate=Candidate();
            verify(candidate.SourceForNext(null,second,second,nowMs:1100)==first&&
                candidate.SourceForNext(null,first,second,nowMs:1100) is null&&
                candidate.SourceForNext(null,second,third,nowMs:1100) is null&&
                candidate.SourceForNext(null,second,second,nowMs:6001) is null&&
                candidateStore.Get(first)==candidateGrant,
                "candidate source must be exact visible next route, no persistence, five-second lease");
            foreach(var badRoute in new[]{third,other,second+"#reader",second+"?reader=1",
                second.Replace("manhuaplus.com","www.manhuaplus.com")}) {
                var x=new FavoriteProgress.Session(candidateStore,candidateGrant);
                verify(x.AttachExplicitCurrent(first,true)&&!x.ObserveSameDocument(first,first,badRoute,true,1000)&&
                    !x.HasRouteCandidate&&candidateStore.Get(first)==candidateGrant,
                    "same-document candidate refuses skip, wrong series, fragment, query and origin");
            }
            foreach(var changed in new[]{third,second+"?reader=1",second+"#reader",first}) {
                candidate=Candidate();
                verify(!candidate.ObserveSameDocument(null,second,changed,true,1100)&&
                    candidateStore.Get(first)==candidateGrant,"second route change revokes inert candidate");
            }
            candidate=Candidate();
            verify(!candidate.Begin(31,candidate.SourceForNext(null,second,second,1100),second,false,false,true,true,nowMs:1100)&&
                candidateDiagnostic.Reason==FavoriteProgress.Stage.NoUserGesture&&candidateStore.Get(first)==candidateGrant,
                "background same-target top-level request cannot advance candidate");
            candidate=Candidate();
            verify(!candidate.Begin(32,candidate.SourceForNext(null,second,second,6001),second,true,false,true,true,nowMs:6001)&&
                candidateDiagnostic.Reason==FavoriteProgress.Stage.SameDocumentPathExpired&&candidateStore.Get(first)==candidateGrant,
                "expired candidate refuses even deliberate request");
            candidate=Candidate();
            verify(!candidate.Begin(33,candidate.SourceForNext(null,second,second,1100),third,true,false,true,true,nowMs:1100)&&
                candidateStore.Get(first)==candidateGrant,"candidate cannot authorize different real next target");
            candidate=Candidate();
            verify(!candidate.Begin(34,candidate.SourceForNext(null,second,second,1100),second,true,true,true,true,nowMs:1100)&&
                candidateStore.Get(first)==candidateGrant,"candidate cannot authorize redirect");
            candidate=Candidate();
            verify(!candidate.Begin(35,candidate.SourceForNext(null,second,second,1100),second,true,false,true,false,nowMs:1100)&&
                candidateStore.Get(first)==candidateGrant,"hidden tab candidate is never proof");
            candidate=Candidate();
            verify(!candidate.Begin(36,candidate.SourceForNext(null,"unsent draft",second,1100),second,true,false,true,true,nowMs:1100)&&
                candidateStore.Get(first)==candidateGrant,"address draft blocks candidate receipt");
            candidate=Candidate();
            verify(candidate.Begin(37,candidate.SourceForNext(null,second,second,1100),second,true,false,false,true,
                nativeReload:true,nowMs:1100),"candidate can bind exact genuine native reload");
            candidate.Content(37,second,false);candidate.Dom(37,second);
            verify(!candidate.Complete(37,second,true,true)&&candidateStore.Get(first)==candidateGrant,
                "candidate reload without actual matching GET never advances");
            candidate=Candidate();
            verify(candidate.Begin(38,candidate.SourceForNext(null,second,second,1100),second,true,false,true,true,nowMs:1100),
                "candidate genuine next document arms");
            candidate.DocumentRequest(second,"GET",true);candidate.Content(38,second,false);candidate.Dom(38,second);
            verify(!candidate.Complete(38,second,false,true)&&candidateStore.Get(first)==candidateGrant,
                "failed or partial candidate document cannot advance");
            candidate=Candidate();
            verify(candidate.Begin(39,candidate.SourceForNext(null,second,second,1100),second,true,false,true,true,nowMs:1100),
                "candidate stale-revision fixture arms");
            candidate.DocumentRequest(second,"GET",true);candidate.Content(39,second,false);candidate.Dom(39,second);
            candidateGrant=candidateStore.Reset(first)!;
            verify(!candidate.Complete(39,second,true,true)&&candidateStore.Get(first)==candidateGrant,
                "candidate consent revision revoked before full commit");
            candidate=Candidate();
            verify(candidate.Begin(40,candidate.SourceForNext(null,second,second,1100),second,true,false,true,true,nowMs:1100),
                "exact candidate followed by real deliberate new document");
            candidate.DocumentRequest(second,"GET",true);candidate.Content(40,second,false);candidate.Dom(40,second);
            verify(candidate.Complete(40,second,true,true)&&candidateStore.Get(first)?.Last==second&&
                File.ReadAllText(candidateSaved)==candidateOriginalFile&&candidateStore.Get(other)==independentGrant,
                "only actual exact full next GET advances candidate and preserves original");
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
            string readdedOriginal=File.ReadAllText(saved);
            var newGrant=store.Enable(first)!;
            diagnostic.Start(FavoriteProgress.Stage.ResumeRequested);
            traced=new FavoriteProgress.Session(store,newGrant,diagnostic);
            verify(traced.Begin(31,null,first,false,false,true,true),"explicit resume arms original chapter");
            traced.DocumentRequest(first,"GET",true);traced.Content(31,first,false);traced.Dom(31,first);
            verify(traced.Complete(31,first,true,true)&&traced.ObserveSameDocument(first,first,first+"#reader",true)&&
                traced.Begin(32,traced.SourceForNext(null,first,first+"#reader"),second,true,false,true,true),
                "explicit resume survives verified same-chapter fragment and arms exact next");
            traced.DocumentRequest(second,"GET",true);traced.Content(32,second,false);traced.Dom(32,second);
            verify(traced.Complete(32,second,true,true)&&store.Get(first)?.Last==second&&File.ReadAllText(saved)==readdedOriginal,
                "full exact next after fragment advances only immutable local progress");
            var point=store.Get(first)!;
            traced=new FavoriteProgress.Session(store,point,diagnostic);
            verify(traced.AttachExplicitCurrent(second,true)&&traced.ObserveSameDocument(second,second,second+"#reader",true),
                "fragment consent-revocation fixture attaches");
            store.Disable(first);
            verify(!traced.Begin(33,traced.SourceForNext(null,second,second+"#reader"),third,true,false,true,true)&&
                store.Get(first) is null,"revoked progress consent cannot be resurrected by a fragment proof");
        } finally {Directory.Delete(dir,true);}
    }
}
