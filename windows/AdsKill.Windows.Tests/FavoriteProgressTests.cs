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
            // A renderer path is inert. Even a subsequent complete GET
            // with IsUserInitiated may come from a timer; only the native
            // owner CTA can authorize the exact reload receipt.
            string candidateSaved=Path.Combine(dir,"candidate-saved.txt"),candidatePoint=Path.Combine(dir,"candidate-progress.json");
            var candidateList=new SavedSites(candidateSaved);
            verify(candidateList.Save(first),"candidate fixture separate original");
            var candidateStore=new FavoriteProgress.Store(candidateSaved,candidatePoint);
            var candidateGrant=candidateStore.Enable(first)!;
            var candidateDiagnostic=new FavoriteProgress.Diagnostic();
            FavoriteProgress.Session Candidate() {
                candidateDiagnostic.Start(FavoriteProgress.Stage.AttachRequested);
                var x=new FavoriteProgress.Session(candidateStore,candidateGrant,candidateDiagnostic);
                verify(x.AttachExplicitCurrent(first,true)&&
                    x.ObserveSameDocument(first,first,second,true,1000)&&x.HasRouteCandidate&&
                    x.CanVerifyRoute(second,second,true,1100)&&candidateStore.Get(first)==candidateGrant,
                    "exact adjacent SPA route offers explicit CTA but writes nothing");
                return x;
            }
            void Receipt(FavoriteProgress.Session x,ulong id) {
                x.DocumentRequest(second,"GET",true);x.Content(id,second,false);x.Dom(id,second);
            }
            foreach(bool gesture in new[]{false,true}) {
                var x=Candidate();
                verify(x.Begin(31,x.SourceForNext(null,second,second,1100),second,gesture,false,true,true,nowMs:1100),
                    "page navigation can obtain proof-only receipt but not CTA authorization");
                Receipt(x,31);
                verify(x.Complete(31,second,true,true,1200)&&candidateStore.Get(first)==candidateGrant&&
                    x.CanVerifyRoute(second,second,true,1200),
                    "complete same-target page GET, including inherited gesture, never writes");
            }
            foreach(var badRoute in new[]{third,other,second+"#reader",second+"?reader=1",
                second.Replace("manhuaplus.com","www.manhuaplus.com")}) {
                var x=new FavoriteProgress.Session(candidateStore,candidateGrant);
                verify(x.AttachExplicitCurrent(first,true)&&!x.ObserveSameDocument(first,first,badRoute,true,1000)&&
                    !x.HasRouteCandidate&&candidateStore.Get(first)==candidateGrant,
                    "candidate refuses skip, wrong series, fragment, query and origin");
            }
            foreach(var changed in new[]{third,second+"?reader=1",second+"#reader",first}) {
                var x=Candidate();
                verify(!x.ObserveSameDocument(null,second,changed,true,1100)&&!x.HasRouteCandidate&&
                    candidateStore.Get(first)==candidateGrant,"second route change revokes inert candidate");
            }
            var candidate=Candidate();
            verify(!candidate.AuthorizeRouteVerification("draft",second,true,1100)&&
                candidateStore.Get(first)==candidateGrant,"draft cannot authorize owner CTA");
            candidate=Candidate();
            verify(!candidate.AuthorizeRouteVerification(second,second,false,1100)&&
                candidateStore.Get(first)==candidateGrant,"hidden tab cannot authorize owner CTA");
            candidate=Candidate();
            verify(!candidate.AuthorizeRouteVerification(second,second,true,61001)&&
                candidateDiagnostic.Reason==FavoriteProgress.Stage.SameDocumentPathExpired&&candidateStore.Get(first)==candidateGrant,
                "expired candidate cannot authorize owner CTA");
            candidate=Candidate();
            verify(candidate.AuthorizeRouteVerification(second,second,true,1100)&&
                !candidate.Begin(32,candidate.SourceForNext(null,second,second,6200),second,true,false,false,true,nativeReload:true,nowMs:6200)&&
                candidateDiagnostic.Reason==FavoriteProgress.Stage.OwnerVerificationExpired,
                "expired owner token cannot authorize even exact reload");
            candidate=Candidate();
            verify(candidate.AuthorizeRouteVerification(second,second,true,1100)&&
                !candidate.Begin(33,first,second,true,false,true,true,nowMs:1150)&&
                candidateStore.Get(first)==candidateGrant,"renderer new document cannot consume explicit reload authorization");
            candidate=Candidate();
            verify(candidate.AuthorizeRouteVerification(second,second,true,1100)&&
                !candidate.Begin(34,first,second,true,true,false,true,nativeReload:true,nowMs:1150)&&
                candidateStore.Get(first)==candidateGrant,"redirect cannot consume owner authorization");
            candidate=Candidate();
            verify(candidate.AuthorizeRouteVerification(second,second,true,1100)&&
                !candidate.Begin(35,first,third,true,false,false,true,nativeReload:true,nowMs:1150)&&
                candidateStore.Get(first)==candidateGrant,"owner token exact target only");
            FavoriteProgress.Session Authorized(ulong id) {
                var x=Candidate();
                verify(x.AuthorizeRouteVerification(second,second,true,1100)&&
                    x.Begin(id,x.SourceForNext(null,second,second,1150),second,false,false,false,true,nativeReload:true,nowMs:1150),
                    "native owner CTA arms one exact reload without trusting WebView gesture flag");
                return x;
            }
            candidate=Authorized(36);
            candidate.Content(36,second,false);candidate.Dom(36,second);
            verify(!candidate.Complete(36,second,true,true,1200)&&candidateStore.Get(first)==candidateGrant,
                "owner reload without actual GET cannot advance");
            candidate=Authorized(37);Receipt(candidate,37);
            verify(!candidate.Complete(37,second,false,true,1200)&&candidateStore.Get(first)==candidateGrant,
                "owner reload incomplete/error cannot advance");
            candidate=Authorized(38);Receipt(candidate,38);
            candidate.Revoke(FavoriteProgress.Stage.SourceMismatch);
            verify(!candidate.Complete(38,second,true,true,1200)&&candidateStore.Get(first)==candidateGrant,
                "draft edited during owner reload revokes pending lease");
            candidate=Authorized(39);Receipt(candidate,39);
            candidateGrant=candidateStore.Reset(first)!;
            verify(!candidate.Complete(39,second,true,true,1200)&&candidateStore.Get(first)==candidateGrant,
                "revision revoked before owner reload commit cannot write");
            candidate=Authorized(40);Receipt(candidate,40);
            verify(candidate.Complete(40,second,true,true,1200)&&candidateStore.Get(first)?.Last==second&&
                File.ReadAllText(candidateSaved).Trim()==first&&!candidate.HasRouteVerification,
                "only explicit owner CTA plus full exact reload writes progress and preserves original");
            // Exact Windows storage transaction under a held QA-like
            // reader. File.Move overwrite can refuse even delete-sharing
            // destination handles; do not assume read sharing alone fixes
            // overlapping UI/file polling. The product never retries here.
            if(OperatingSystem.IsWindows()) {
                foreach(var share in new[]{FileShare.ReadWrite,FileShare.Read|FileShare.Delete}) {
                    string lockDir=Path.Combine(dir,"move-proof-"+(int)share);
                    Directory.CreateDirectory(lockDir);
                    string proofSaved=Path.Combine(lockDir,"saved.txt"),proofPoint=Path.Combine(lockDir,"points.json");
                    var proofList=new SavedSites(proofSaved);
                    verify(proofList.Save(first)&&proofList.Save(other),"atomic move proof exact independent originals");
                    var proofStore=new FavoriteProgress.Store(proofSaved,proofPoint);
                    var prior=proofStore.Enable(first)!;
                    int error=0;FavoriteProgress.Entry? result=null;
                    using(var held=new FileStream(proofPoint,FileMode.Open,FileAccess.Read,share)) {
                        try {result=proofStore.Enable(other);}
                        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {error=ex.HResult&0xffff;}
                    }
                    Console.WriteLine("READING_ATOMIC_MOVE_PROBE share="+(int)share+" code="+error+" wrote="+(result is not null));
                    verify(proofStore.Get(first)==prior,"held-reader transaction never changes prior grant");
                    if(share==FileShare.ReadWrite)
                        verify(result is null&&(error==5||error==32)&&proofStore.Get(other) is null,
                            "Windows no-delete reader deterministically refuses actual Store.Enable atomic overwrite");
                    if(result is null) {
                        verify((error==5||error==32)&&proofStore.Get(other) is null,
                            "held reader refusal leaves exact prior file and no new grant");
                        var afterClose=proofStore.Enable(other);
                        verify(afterClose is not null&&proofStore.Get(other)==afterClose&&proofStore.Get(first)==prior,
                            "after reader closes actual atomic Store.Enable succeeds with exact independent revisions");
                    } else {
                        verify(error==0&&proofStore.Get(other)==result&&result.Original==other&&result.Last==other,
                            "delete-sharing atomic replacement success retains exact new grant");
                        var afterClose=proofStore.Reset(other);
                        verify(afterClose is not null&&afterClose.Revision!=result.Revision&&proofStore.Get(first)==prior,
                            "reader closed before exact subsequent atomic reset");
                    }
                }
            }
            // Manual address marking is local-only, strict adjacent bare
            // chapter grammar; no session or native GET is inferred.
            var manualGrant=candidateStore.Reset(first)!;
            foreach(var bad in new[]{third,other,second+"?reader=1",second+"#reader",
                second.Replace("manhuaplus.com","www.manhuaplus.com")})
                verify(candidateStore.MarkAddress(manualGrant,bad) is null&&candidateStore.Get(first)==manualGrant,
                    "manual marker refuses skip, another series/origin, query or fragment");
            var marked=candidateStore.MarkAddress(manualGrant,second)!;
            verify(marked.Manual&&marked.Last==second&&marked.Revision!=manualGrant.Revision&&
                candidateStore.Get(first)==marked&&candidateStore.MarkAddress(manualGrant,second) is null&&
                File.ReadAllText(candidateSaved).Trim()==first,"manual local address stores distinct flag and exact revision, original untouched");
            var verified=candidateStore.Advance(marked,third)!;
            verify(!verified.Manual&&verified.Last==third&&candidateStore.Get(first)==verified,
                "verified subsequent progress clears manual provenance");
            manualGrant=candidateStore.Reset(first)!;
            marked=candidateStore.MarkAddress(manualGrant,second)!;
            var resetManual=candidateStore.Reset(first)!;
            verify(!resetManual.Manual&&resetManual.Last==first&&candidateStore.Get(first)==resetManual&&
                candidateStore.MarkAddress(marked,third) is null,"existing reset undoes manual marker and invalidates revision");
            candidateStore.Disable(first);
            verify(candidateStore.MarkAddress(resetManual,second) is null&&candidateStore.Get(first) is null,
                "disabled grant cannot be manually marked");
            const string origin="https://manhuaplus.com";
            var normalDoc=new BrowserNormalDocument();
            normalDoc.Begin(100,second,origin,false);
            verify(normalDoc.Complete(100,second,origin,true,200,false)==BrowserNormalDocument.Evidence.FullHttp,
                "seed exact normal document for cached receipt");
            normalDoc.Begin(101,second,origin,true);
            var known=normalDoc.Complete(101,second,origin,true,304,false);
            var manualDocument=ManualChapterDocument.Capture(101,second,origin,true,known);
            verify(known==BrowserNormalDocument.Evidence.KnownHistory&&manualDocument is not null&&
                manualDocument.Current(101,second,second,origin,true,true),
                "exact native known-history successful 304 may offer local-only address marker");
            verify(ManualChapterDocument.Capture(102,second,origin,true,BrowserNormalDocument.Evidence.FullHttp) is not null,
                "exact successful full normal document may offer manual address marker");
            foreach(var evidence in new[]{BrowserNormalDocument.Evidence.None,BrowserNormalDocument.Evidence.PartialHttp})
                verify(ManualChapterDocument.Capture(101,second,origin,true,evidence) is null,
                    "partial/no receipt or same-document route cannot offer manual mark");
            verify(ManualChapterDocument.Capture(101,second,origin,false,known) is null&&
                ManualChapterDocument.Capture(101,second,origin,false,BrowserNormalDocument.Evidence.FullHttp) is null&&
                ManualChapterDocument.Capture(101,second,origin,true,BrowserNormalDocument.Evidence.FullHttp,errorPage:true) is null&&
                ManualChapterDocument.Capture(101,second+"?reader=1",origin,true,known) is null&&
                ManualChapterDocument.Capture(101,second+"#reader",origin,true,known) is null&&
                ManualChapterDocument.Capture(101,second,"https://www.manhuaplus.com",true,known) is null,
                "failed/error page, query, fragment and wrong origin cannot nominate address");
            verify(!manualDocument!.Current(102,second,second,origin,true,true)&&
                !manualDocument.Current(101,"draft",second,origin,true,true)&&
                !manualDocument.Current(101,second,third,origin,true,true)&&
                !manualDocument.Current(101,second,second,"https://www.manhuaplus.com",true,true)&&
                !manualDocument.Current(101,second,second,origin,false,true)&&
                !manualDocument.Current(101,second,second,origin,true,false),
                "manual confirmation requires same navigation, exact displayed/current address, origin, foreground and ordinary tab");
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
