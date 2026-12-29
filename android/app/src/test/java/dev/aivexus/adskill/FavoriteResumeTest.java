package dev.aivexus.adskill;

import static org.junit.Assert.*;
import org.junit.Test;
import org.junit.runner.RunWith;
import org.robolectric.RobolectricTestRunner;
import org.robolectric.RuntimeEnvironment;
import org.robolectric.annotation.Config;

@RunWith(RobolectricTestRunner.class)
@Config(sdk = 35)
public class FavoriteResumeTest {
    private static final String BASE = "https://manhuaplus.com/manga/tales-of-demons-and-gods01/";
    private static final String FIRST = BASE + "chapter-530-1/";
    private static final String SECOND = BASE + "chapter-530-2/";

    @Test public void explicitWideUpgradePreservesPreviouslySavedPointAndOldOptInNeverGrants() {
        var store=new FavoriteResume(RuntimeEnvironment.getApplication());
        String original="https://reader.example.org/read/public-guide/",saved=original+"next-part/";
        store.enableOrReset(274,original);
        assertTrue(store.saveManual(274,original,saved));
        assertFalse(store.automaticEnabled(274,original));
        long before=store.revision(274);
        assertTrue(store.upgradeAutomatic(274,original));
        assertTrue(store.automaticEnabled(274,original));
        assertEquals(saved,store.destination(274,original));
        assertTrue(store.revision(274)>before);
        store.disable(274);
        assertFalse(store.upgradeAutomatic(274,original));
        assertFalse(store.automaticEnabled(274,original));
    }

    @Test public void wideConsentBindsExactFavoriteIdentityAndDoesNotTrustBooleanFlags() {
        var ctx=RuntimeEnvironment.getApplication();
        var store=new FavoriteResume(ctx);
        long id=275;
        String original="https://reader.example.org/catalogo/collezione-estate/",
                changed="https://reader.example.org/catalogo/collezione-inverno/",
                other="https://other.example.org/catalogo/collezione-estate/";
        store.enableAutomatic(id,original);
        assertTrue(store.automaticEnabled(id,original));
        assertFalse(store.automaticEnabled(id,changed));
        assertFalse(store.automaticEnabled(id,other));
        var pending=new FavoriteResume.ReadingSession(id,changed,changed,true,store.revision(id));
        assertTrue(pending.initialRequest(changed,true));
        assertFalse(pending.commit(store,changed));
        store.enableOrReset(id,original);
        assertTrue(store.automaticEnabled(id,original));
        store.enableOrReset(id,changed);
        assertFalse(store.automaticEnabled(id,original));
        assertFalse(store.automaticEnabled(id,changed));
        store.enableAutomatic(id,other);
        assertTrue(store.automaticEnabled(id,other));
        assertFalse(store.automaticEnabled(id,original));
        ctx.getSharedPreferences("selected_favorite_resume_v1",android.content.Context.MODE_PRIVATE)
            .edit().putBoolean("auto_opt_"+id,true).apply();
        assertFalse(store.automaticEnabled(id,other));
        assertFalse(store.automaticEnabled(id,original));
    }

    @Test public void missingOptionalMethodRetainsOnlyNarrowManualSaveWithoutAutomaticWrite() {
        var store=new FavoriteResume(RuntimeEnvironment.getApplication());
        String original="https://reader.example.org/read/public-guide/",
                page="https://reader.example.org/read/second-page/",
                third="https://reader.example.org/read/third-page/",
                arbitrary="https://reader.example.org/catalogo/collezione-estate/";
        long id=276;
        store.enableAutomatic(id,original);
        var flow=new FavoriteResume.ReadingSession(id,original,original,true,store.revision(id));
        assertTrue(flow.initialRequest(original,true));
        assertTrue(flow.commit(store,original));
        assertTrue(flow.nextRequest(original,page,true));
        assertFalse(flow.preserveLegacyManualPending(store,third));
        assertTrue(flow.preserveLegacyManualPending(store,page));
        assertFalse(flow.methodScope());
        assertFalse(flow.pendingMethodRequired());
        assertEquals(original,store.destination(id,original));
        assertFalse(flow.save(store,page)); // no native commit yet
        assertTrue(flow.commit(store,page));
        assertEquals(original,store.destination(id,original)); // no automatic progress
        assertTrue(flow.save(store,page)); // previous explicit manual path only
        assertEquals(page,store.destination(id,original));
        assertFalse(flow.nextRequest(page,arbitrary,true));
        assertTrue(flow.nextRequest(page,third,true));
        assertTrue(flow.commit(store,third));
        assertEquals(page,store.destination(id,original));
        store.enableAutomatic(id,original);
        flow=new FavoriteResume.ReadingSession(id,original,original,true,store.revision(id));
        assertTrue(flow.initialRequest(original,true));
        assertTrue(flow.commit(store,original));
        assertTrue(flow.nextRequest(original,arbitrary,true));
        assertFalse(flow.preserveLegacyManualPending(store,arbitrary));
        assertFalse(flow.commit(store,arbitrary));
        assertEquals(original,store.destination(id,original));
        store.disable(id);
        assertFalse(flow.preserveLegacyManualPending(store,arbitrary));
    }

    @Test public void wideOptInRequiresVerifiedMethodAndPreservesLegacyBoundaries() {
        var ctx=RuntimeEnvironment.getApplication();
        var store=new FavoriteResume(ctx);
        String root="https://reader.example.org/",first=root+"catalogo/collezione-estate", next=root+"wiki/Example_Title";
        store.enableOrReset(271,root);
        assertFalse(store.automaticEnabled(271,root));
        store.enableAutomatic(271,root);
        assertTrue(store.automaticEnabled(271,root));
        var flow=new FavoriteResume.ReadingSession(271,root,root,true,store.revision(271));
        assertTrue(flow.initialRequest(root,true));
        assertTrue(flow.commit(store,root));
        assertFalse(flow.nextRequest(root,first,false));
        assertFalse(flow.nextRequest(root,first+"?token=synthetic",true));
        assertTrue(flow.nextRequest(root,first,true));
        assertTrue(flow.pendingMethodRequired());
        assertFalse(flow.commit(store,first));
        assertEquals(root,store.destination(271,root));
        assertTrue(flow.commit(store,first,true));
        assertEquals(first,store.destination(271,root));
        assertTrue(flow.nextRequest(first,next,true));
        assertTrue(flow.commit(store,next,true));
        assertEquals(next,new FavoriteResume(ctx).destination(271,root));
        assertTrue(flow.nextRequest(next,first,true));
        store.enableOrReset(271,root);
        assertFalse(flow.commit(store,first,true));
        assertEquals(root,store.destination(271,root));
        flow=new FavoriteResume.ReadingSession(271,root,root,true,store.revision(271));
        assertTrue(flow.initialRequest(root,true));
        assertTrue(flow.commit(store,root));
        assertTrue(flow.nextRequest(root,first,true));
        store.disable(271);
        assertFalse(flow.commit(store,first,true));
        assertEquals(root,store.destination(271,root));
    }

    @Test public void wideRootFirstVerifiedChapterAcquiresBoundedAnchorAndKeepsTitle() {
        var store=new FavoriteResume(RuntimeEnvironment.getApplication());
        String root="https://reader.example.org/",landing=root+"manga/synthetic-reading-series/",
                first=landing+"chapter-540.6/",next=landing+"chapter-541/";
        store.enableAutomatic(272,root);
        var flow=new FavoriteResume.ReadingSession(272,root,root,true,store.revision(272));
        assertTrue(flow.initialRequest(root,true));
        assertTrue(flow.commit(store,root));
        assertTrue(flow.nextRequest(root,landing,true));
        assertTrue(flow.commit(store,landing,true));
        assertTrue(flow.nextRequest(landing,first,true));
        assertTrue(flow.commit(store,first,true));
        assertTrue(flow.methodScope());
        assertEquals(first,store.destination(272,root));
        assertTrue(flow.nextRequest(first,next,true));
        assertFalse(flow.commit(store,next));
        assertTrue(flow.commit(store,next,true));
        assertEquals(next,store.destination(272,root));
        assertTrue(flow.nextRequest(next,root+"manga/other-reading-series/chapter-1/",true));
        assertTrue(flow.commit(store,root+"manga/other-reading-series/chapter-1/"));
        assertEquals(next,store.destination(272,root));
        store.enableAutomatic(273,landing);
        flow=new FavoriteResume.ReadingSession(273,landing,landing,true,store.revision(273));
        assertTrue(flow.initialRequest(landing,true));
        assertTrue(flow.commit(store,landing));
        assertTrue(flow.nextRequest(landing,first,true));
        assertTrue(flow.commit(store,first,true));
        assertTrue(flow.nextRequest(first,next,true));
        assertFalse(flow.commit(store,next));
        assertTrue(flow.commit(store,next,true));
        assertEquals(next,store.destination(273,landing));
    }

    @Test public void activityResumeRequiresBothExactNativeCommitReceipts() {
        assertFalse(FavoriteResume.hasExactCommitReceipt(null, null, null));
        assertFalse(FavoriteResume.hasExactCommitReceipt(FIRST, null, FIRST));
        assertFalse(FavoriteResume.hasExactCommitReceipt(FIRST, FIRST, null));
        assertFalse(FavoriteResume.hasExactCommitReceipt(SECOND, FIRST, FIRST));
        assertFalse(FavoriteResume.hasExactCommitReceipt(SECOND, FIRST, SECOND));
        assertFalse(FavoriteResume.hasExactCommitReceipt(SECOND, SECOND, FIRST));
        assertTrue(FavoriteResume.hasExactCommitReceipt(SECOND, SECOND, SECOND));
    }

    @Test public void publisherAdjacentSplitPartsAdvanceOnlyWithVerifiedDeliberateSameTitle() {
        String first = "https://manhuaplus.com/manga/synthetic-reading-series/chapter-542-1/";
        String second = first.replace("-1/", "-6/");
        String next = first.replace("542-1", "543-1");
        assertTrue(FavoriteResume.supported(first));
        assertTrue(FavoriteResume.supported(second));
        assertTrue(FavoriteResume.autoAdvance(first, second));
        assertTrue(FavoriteResume.autoAdvance(second, next));
        assertTrue(FavoriteResume.autoAdvance(first.replace("manhuaplus.com", "manhuaplus.top").replace("-1/", ".1"),
                second.replace("manhuaplus.com", "manhuaplus.top").replace("-6/", ".6")));
        assertFalse(FavoriteResume.autoAdvance(first, second.replace("manhuaplus.com", "manhuaplus.top")));
        assertFalse(FavoriteResume.autoAdvance(first, second.replace("manhuaplus.com", "www.manhuaplus.com")));
        assertFalse(FavoriteResume.autoAdvance(first, second.replace("synthetic-reading-series", "other-reading-series")));
        assertFalse(FavoriteResume.autoAdvance(first, second + "?style=list"));
        assertFalse(FavoriteResume.autoAdvance(first, second + "#part"));
        assertFalse(FavoriteResume.autoAdvance(first, second.replace("-6/", "-7/")));
        assertFalse(FavoriteResume.autoAdvance(first.replace("manhuaplus.com", "reader.example.org"),
                second.replace("manhuaplus.com", "reader.example.org")));
        var store = new FavoriteResume(RuntimeEnvironment.getApplication());
        store.advance(129, first, first, second);
        assertEquals(first, store.destination(129, first));
        store.enableOrReset(129, first);
        var flow = new FavoriteResume.ReadingSession(129, first, first);
        assertTrue(flow.initialRequest(first, true));
        assertTrue(flow.commit(store, first));
        assertFalse(flow.nextRequest(first, second, false));
        assertEquals(first, store.destination(129, first));
        assertTrue(flow.nextRequest(first, second, true));
        assertFalse(flow.commit(store, next));
        assertEquals(first, store.destination(129, first));
        assertTrue(flow.commit(store, second));
        assertEquals(second, store.destination(129, first));
        assertTrue(flow.nextRequest(second, next, true));
        assertTrue(flow.commit(store, next));
        assertEquals(next, new FavoriteResume(RuntimeEnvironment.getApplication()).destination(129, first));
    }

    @Test public void resumeIsExplicitIndependentAndResetDoesNotChangeOriginal() {
        var ctx = RuntimeEnvironment.getApplication();
        var store = new FavoriteResume(ctx);
        assertFalse(store.enabled(41, FIRST));
        store.advance(41, FIRST, FIRST, SECOND);
        assertEquals(FIRST, store.destination(41, FIRST));
        store.enableOrReset(41, FIRST);
        assertTrue(store.enabled(41, FIRST));
        assertFalse(store.enabled(42, FIRST));
        store.advance(41, FIRST, FIRST, SECOND);
        assertEquals(SECOND, new FavoriteResume(ctx).destination(41, FIRST));
        assertEquals(FIRST, store.destination(42, FIRST));
        store.advance(41, FIRST, FIRST, BASE + "chapter-531/");
        assertEquals(SECOND, store.destination(41, FIRST));
        store.enableOrReset(41, FIRST);
        assertEquals(FIRST, store.destination(41, FIRST));
        store.disable(41);
        assertFalse(new FavoriteResume(ctx).enabled(41, FIRST));
    }

    @Test public void checkmarkCanPersistWithoutSavingAnUnsafeUrl() {
        var ctx = RuntimeEnvironment.getApplication();
        var store = new FavoriteResume(ctx);
        String manual = "https://manhuaplus.com/read/public-reading-guide/";
        String point = manual + "next-reading-page/";
        String unsafe = "https://manhuaplus.com/account/?token=synthetic";
        assertFalse(store.enabled(80, manual));
        store.enableOrReset(80, manual);
        assertTrue(new FavoriteResume(ctx).enabled(80, manual));
        assertTrue(store.saveManual(80, manual, point));
        assertFalse(store.saveManual(80, manual, point + "?opaque=secret"));
        assertFalse(store.saveManual(80, manual, point.replace("manhuaplus.com", "elsewhere.example.org")));
        assertFalse(store.saveManual(80, manual, "https://manhuaplus.com/read/private-reading-page/"));
        assertEquals(point, store.destination(80, manual));
        store.enableOrReset(80, manual);
        assertEquals(manual, store.destination(80, manual));
        store.enableOrReset(81, unsafe);
        assertTrue(store.enabled(81, unsafe));
        assertFalse(FavoriteResume.safeManualOrigin(unsafe));
        assertFalse(store.saveManual(81, unsafe, point));
        store.disable(81);
        assertFalse(store.enabled(81, unsafe));
    }

    @Test public void dottedChapterCanAdvanceTwoToWholeChapterButNotBeyond() {
        var store = new FavoriteResume(RuntimeEnvironment.getApplication());
        String dotted = BASE + "chapter-540.6/", target = BASE + "chapter-542/";
        assertTrue(FavoriteResume.supported(dotted));
        assertFalse(FavoriteResume.next(dotted, target));
        store.enableOrReset(91, dotted);
        store.advance(91, dotted, dotted, target);
        assertEquals(target, store.destination(91, dotted));
        assertFalse(FavoriteResume.autoAdvance(dotted, BASE + "chapter-542-2/"));
        assertFalse(FavoriteResume.autoAdvance(dotted, BASE + "chapter-543/"));
        assertFalse(FavoriteResume.autoAdvance(dotted, target + "?synthetic=secret"));
        assertTrue(store.saveManual(91, dotted, BASE + "chapter-545/"));
        assertEquals(BASE + "chapter-545/", store.destination(91, dotted));
        assertFalse(store.saveManual(91, dotted, target + "?token=synthetic"));
        assertFalse(store.saveManual(91, dotted, target.replace("tales-of-demons-and-gods01", "different-series")));
    }

    @Test public void wholeChapterJumpPersistsOnlyAfterDeliberateCommittedNavigation() {
        var ctx = RuntimeEnvironment.getApplication();
        String first = BASE + "chapter-540/", last = BASE + "chapter-542/";
        assertFalse(FavoriteResume.next(first, last));
        assertTrue(FavoriteResume.autoAdvance(first, last));
        assertFalse(FavoriteResume.autoAdvance(first, BASE + "chapter-542-2/"));
        assertFalse(FavoriteResume.autoAdvance(first, BASE + "chapter-543/"));
        assertFalse(FavoriteResume.autoAdvance(first, last + "?qa=synthetic"));
        assertFalse(FavoriteResume.autoAdvance(first, last.replace("tales-of-demons-and-gods01", "different-series")));
        for (long id : new long[]{301, 302}) {
            var store = new FavoriteResume(ctx);
            store.enableOrReset(id, first);
            var flow = new FavoriteResume.ReadingSession(id, first, first);
            assertTrue(id == 301 ? flow.initialRequest(first, true) : flow.acceptsStart(first));
            assertTrue(flow.commit(store, first));
            assertFalse(flow.nextRequest(first, last, false));
            assertEquals(first, store.destination(id, first));
            assertTrue(flow.nextRequest(first, last, true));
            assertEquals(first, store.destination(id, first));
            assertTrue(flow.acceptsStart(last));
            assertTrue(flow.commit(store, last));
            assertEquals(last, new FavoriteResume(ctx).destination(id, first));
            assertEquals(first, store.destination(id + 100, first));
            assertFalse(flow.nextRequest(last, BASE + "chapter-544/?qa=synthetic", true));
            assertFalse(flow.nextRequest(last, BASE + "chapter-544/", false));
        }
    }

    @Test public void genericFavoriteOnlyTracksAfterExplicitSavedChapterAnchor() {
        var ctx = RuntimeEnvironment.getApplication();
        var store = new FavoriteResume(ctx);
        long id = 501;
        String root = "https://manhuaplus.com/", first = BASE + "chapter-540/";
        String last = BASE + "chapter-542/";
        String other = last.replace("tales-of-demons-and-gods01", "different-series");
        store.enableOrReset(id, root);
        assertNull(FavoriteResume.readingAnchor(root, root));
        var unanchored = new FavoriteResume.ReadingSession(id, root, root);
        assertTrue(unanchored.initialRequest(root, true));
        assertTrue(unanchored.commit(store, root));
        assertTrue(unanchored.nextRequest(root, first, true));
        assertTrue(unanchored.commit(store, first));
        assertTrue(unanchored.nextRequest(first, last, true));
        assertTrue(unanchored.commit(store, last));
        assertEquals(root, store.destination(id, root));
        var manual = new FavoriteResume.ReadingSession(id, root, store.destination(id, root));
        assertTrue(manual.acceptsStart(root));
        assertTrue(manual.commit(store, root));
        assertTrue(manual.nextRequest(root, first, true));
        assertTrue(manual.commit(store, first));
        assertTrue(manual.save(store, first)); // explicit action, not an observed link
        assertEquals(first, store.destination(id, root));
        assertEquals(first, FavoriteResume.readingAnchor(root, first));
        var anchored = new FavoriteResume.ReadingSession(id, root, store.destination(id, root));
        assertTrue(anchored.acceptsStart(first));
        assertTrue(anchored.commit(store, first));
        assertFalse(anchored.nextRequest(first, last, false));
        assertFalse(anchored.nextRequest(first, last + "?qa=synthetic", true));
        assertTrue(anchored.nextRequest(first, last, true));
        assertTrue(anchored.commit(store, last));
        assertEquals(last, new FavoriteResume(ctx).destination(id, root));
        assertTrue(anchored.nextRequest(last, other, true));
        assertTrue(anchored.commit(store, other));
        String otherNext = other.replace("chapter-542", "chapter-543");
        assertTrue(anchored.nextRequest(other, otherNext, true));
        assertTrue(anchored.commit(store, otherNext));
        assertEquals(last, store.destination(id, root)); // never follows a different series automatically
        assertEquals(root, store.destination(id + 1, root));
        store.disable(id);
        assertFalse(anchored.commit(store, otherNext));
        assertEquals(root, store.destination(id, root));
        assertNull(FavoriteResume.readingAnchor(root, first + "?qa=synthetic"));
        assertNull(FavoriteResume.readingAnchor(root, first.replace("manhuaplus.com", "elsewhere.example.org")));
        assertNull(FavoriteResume.readingAnchor("https://manhuaplus.com/manga/synthetic-book/", first));
        assertNull(FavoriteResume.readingAnchor("https://manhuaplus.com/login/", first));
    }

    @Test public void genericRootPreservesExplicitSplitChapterAnchor() {
        var ctx = RuntimeEnvironment.getApplication();
        var store = new FavoriteResume(ctx);
        long id = 502;
        String root = "https://manhuaplus.com/";
        String first = BASE + "chapter-540.6/", whole = BASE + "chapter-541/";
        String part = BASE + "chapter-541.6/", last = BASE + "chapter-542/";
        assertTrue(FavoriteResume.supported(first));
        assertTrue(FavoriteResume.manualPoint(root, first));
        assertFalse(FavoriteResume.manualPoint(root, first + "?token=synthetic"));
        assertFalse(FavoriteResume.manualPoint(root, first + "#private"));
        assertFalse(FavoriteResume.manualPoint(root, first.replace("manhuaplus.com", "elsewhere.example.org")));
        assertFalse(FavoriteResume.manualPoint(root, first.replace("tales-of-demons-and-gods01", "private-reading-series")));
        assertFalse(FavoriteResume.manualPoint(root, "https://manhuaplus.com/read/opaque.6/path/"));
        assertFalse(FavoriteResume.manualPoint("https://manhuaplus.com/manga/synthetic-book/", first));
        store.enableOrReset(id, root);
        var manual = new FavoriteResume.ReadingSession(id, root, root);
        assertTrue(manual.acceptsStart(root));
        assertTrue(manual.commit(store, root));
        assertTrue(manual.nextRequest(root, first, true));
        assertTrue(manual.commit(store, first));
        assertEquals(root, store.destination(id, root)); // no inferred anchor
        assertTrue(manual.save(store, first)); // explicit owner save
        assertEquals(first, store.destination(id, root));
        assertEquals(first, FavoriteResume.readingAnchor(root, first));
        var anchored = new FavoriteResume.ReadingSession(id, root, store.destination(id, root));
        assertTrue(anchored.acceptsStart(first));
        assertTrue(anchored.commit(store, first));
        assertFalse(anchored.nextRequest(first, whole, false));
        assertTrue(anchored.nextRequest(first, whole, true));
        assertTrue(anchored.commit(store, whole));
        assertEquals(whole, store.destination(id, root));
        assertTrue(anchored.nextRequest(whole, part, true));
        assertEquals(whole, store.destination(id, root));
        assertTrue(anchored.commit(store, part));
        assertEquals(part, store.destination(id, root));
        assertTrue(anchored.nextRequest(part, last, true));
        assertTrue(anchored.commit(store, last));
        assertEquals(last, new FavoriteResume(ctx).destination(id, root));
        assertFalse(anchored.nextRequest(last, BASE + "chapter-543/?token=synthetic", true));
        store.disable(id);
        assertEquals(root, store.destination(id, root));
    }

    @Test public void wholeChapterToSplitThenFollowingWholeKeepsContiguousProgress() {
        var ctx = RuntimeEnvironment.getApplication();
        var store = new FavoriteResume(ctx);
        String original = BASE + "chapter-540.6/", whole = BASE + "chapter-541/";
        String part = BASE + "chapter-541.6/", target = BASE + "chapter-542/";
        store.enableOrReset(92, original);
        store.advance(92, original, original, whole);
        assertEquals(whole, store.destination(92, original));
        assertFalse(FavoriteResume.autoAdvance(whole, part + "?private=synthetic"));
        assertFalse(FavoriteResume.autoAdvance(whole, part.replace("tales-of-demons-and-gods01", "different-series")));
        assertFalse(FavoriteResume.autoAdvance(part, whole));
        assertFalse(FavoriteResume.autoAdvance(part, BASE + "chapter-541.9/"));
        store.advance(92, original, whole, part);
        assertEquals(part, store.destination(92, original));
        store.advance(92, original, part, target);
        assertEquals(target, new FavoriteResume(ctx).destination(92, original));
    }

    @Test public void recognizedIntegerReaderNeverUsesGeneralManualPathFallback() {
        var ctx = RuntimeEnvironment.getApplication();
        var store = new FavoriteResume(ctx);
        final String other = "https://manhuaplus.com/manga/another-reading-series/chapter-2/";
        store.enableOrReset(99, FIRST);
        assertFalse(store.saveManual(99, FIRST, other));
        assertEquals(FIRST, store.destination(99, FIRST));
        // A stale row produced by an older build must also fail the new reopen guard.
        ctx.getSharedPreferences("selected_favorite_resume_v1", android.content.Context.MODE_PRIVATE)
            .edit().putString("resume_99", other).apply();
        assertEquals(FIRST, new FavoriteResume(ctx).destination(99, FIRST));
        assertTrue(store.saveManual(99, FIRST, SECOND));
        assertEquals(SECOND, store.destination(99, FIRST));
    }

    @Test public void onlyExactReaderAndImmediateForwardStepQualify() {
        assertTrue(FavoriteResume.next(FIRST, SECOND));
        assertTrue(FavoriteResume.next(SECOND, BASE + "chapter-531/"));
        for (String invalid : new String[]{SECOND + "?auth=synthetic", SECOND + "#private",
                "http://manhuaplus.com/manga/tales-of-demons-and-gods01/chapter-530-2/",
                SECOND.replace("manhuaplus.com", "manhuaplus.com.example.org"),
                SECOND.replace("tales-of-demons-and-gods01", "other-reading-series"),
                BASE + "chapter-531-9/", BASE + "chapter-532/", FIRST,
                BASE + "invite/opaque", BASE + "cdn-cgi/access/"} )
            assertFalse(invalid, FavoriteResume.next(FIRST, invalid));
    }

    @Test public void stableReaderRouteIsHostAndSeriesExactButNotHardcodedToOneHost() {
        String base = "https://reader.example.org/manga/independent-reading-series/chapter-";
        assertTrue(FavoriteResume.supported(base + "1/"));
        assertTrue(FavoriteResume.autoAdvance(base + "1/", base + "2/"));
        assertFalse(FavoriteResume.sameSeries(base + "1/", base.replace("reader.", "www.reader.") + "2/"));
        assertFalse(FavoriteResume.sameSeries(base + "1/", base.replace("independent-reading-series", "other-reading-series") + "2/"));
        assertFalse(FavoriteResume.supported(base + "2/?token=synthetic"));
        assertFalse(FavoriteResume.supported(base.replace("reader.example.org", "login.example.org") + "2/"));
        assertFalse(FavoriteResume.supported(base.replace("reader.example.org", "aivexus.pages.dev") + "2/"));
    }

    @Test public void bothEngineReadingLeasesPersistOnlyACommittedDeliberateChapter() {
        var store = new FavoriteResume(RuntimeEnvironment.getApplication());
        String first = BASE + "chapter-540.6/", whole = BASE + "chapter-541/";
        String part = BASE + "chapter-541.6/", last = BASE + "chapter-542/";
        for (long id : new long[]{201, 202}) {
            store.enableOrReset(id, first);
            // Gecko initial navigation event versus WebView loadUrl callback elision.
            var flow = new FavoriteResume.ReadingSession(id, first, first);
            if (id == 201) assertTrue(flow.initialRequest(first, true));
            else assertTrue(flow.acceptsStart(first));
            assertTrue(flow.commit(store, first));
            assertFalse(flow.nextRequest(first, whole, false)); // redirect or unsolicited request
            assertFalse(flow.nextRequest(first, whole + "?token=synthetic", true));
            assertFalse(flow.nextRequest(first, whole.replace("manhuaplus.com", "elsewhere.example.org"), true));
            assertTrue(flow.nextRequest(first, whole, true));
            assertEquals(first, store.destination(id, first)); // request alone never writes
            assertTrue(flow.acceptsStart(whole));
            assertTrue(flow.commit(store, whole));
            assertTrue(flow.nextRequest(whole, part, true));
            assertTrue(flow.commit(store, part));
            assertTrue(flow.nextRequest(part, last, true));
            assertTrue(flow.commit(store, last));
            assertEquals(last, store.destination(id, first));
            assertTrue(flow.commit(store, last)); // duplicate renderer callback
            assertFalse(flow.nextRequest(last, BASE + "chapter-543/?opaque=secret", true));
            var reopened = new FavoriteResume.ReadingSession(id, first, store.destination(id, first));
            assertTrue(reopened.acceptsStart(last));
            assertTrue(reopened.commit(store, last));
            store.disable(id);
            assertFalse(reopened.commit(store, last));
            assertEquals(first, store.destination(id, first));
        }
    }
}
