package dev.aivexus.geckoprobe;

import static dev.aivexus.geckoprobe.RefreshReleaseDecision.Action.*;

public final class RefreshReleaseDecisionTest {
    private static void expect(boolean actual, String caseName) {
        if (!actual) throw new AssertionError(caseName);
    }

    public static void main(String[] args) {
        var before = new RefreshReleaseDecision();
        expect(before.answer(true, 90) == WAIT, "an affirmative answer alone cannot reload");
        expect(before.release(100) == RELOAD, "affirmative before a deliberate release");
        expect(before.answer(true, 105) == WAIT && !before.waiting(), "no second reload");

        var after = new RefreshReleaseDecision();
        expect(after.release(100) == WAIT && after.waiting(), "wait for APZ after release");
        expect(after.answer(true, 130) == RELOAD && !after.waiting(), "affirmative just after release");

        var exact = new RefreshReleaseDecision();
        exact.release(100);
        expect(exact.answer(true, 100 + RefreshReleaseDecision.GRACE_MS) == RELOAD, "exact deadline");

        var late = new RefreshReleaseDecision();
        late.release(100);
        expect(late.answer(true, 101 + RefreshReleaseDecision.GRACE_MS) == CANCEL, "late answer");

        var negative = new RefreshReleaseDecision();
        negative.release(100);
        expect(negative.answer(false, 130) == CANCEL && !negative.waiting(), "APZ veto after release");

        var earlyNegative = new RefreshReleaseDecision();
        expect(earlyNegative.answer(false, 90) == CANCEL, "APZ veto before release");
        expect(earlyNegative.release(100) != RELOAD, "release cannot override APZ veto");
        System.out.println("PASS: 10 pull-to-refresh release decision assertions");
    }
}
