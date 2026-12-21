package dev.aivexus.geckoprobe;

/** A single Gecko touch block; the view owns cancellation and candidate identity. */
final class RefreshReleaseDecision {
    static final long GRACE_MS = 120;
    enum Action { WAIT, RELOAD, CANCEL }

    private long releaseAt = -1;
    private boolean affirmative;
    private boolean finished;

    Action answer(boolean allowed, long now) {
        if (finished) return Action.WAIT;
        if (!allowed) {
            finished = true;
            return Action.CANCEL;
        }
        affirmative = true;
        if (releaseAt < 0) return Action.WAIT;
        finished = true;
        return now - releaseAt <= GRACE_MS ? Action.RELOAD : Action.CANCEL;
    }

    Action release(long eventTime) {
        if (finished || releaseAt >= 0) return Action.WAIT;
        releaseAt = eventTime;
        if (!affirmative) return Action.WAIT;
        finished = true;
        return Action.RELOAD;
    }

    boolean waiting() {
        return !finished;
    }
}
