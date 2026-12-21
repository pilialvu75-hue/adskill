package dev.aivexus.geckoprobe;

import android.content.Context;
import android.os.SystemClock;
import android.view.MotionEvent;
import android.view.ViewConfiguration;
import android.view.accessibility.AccessibilityManager;
import java.util.function.Supplier;
import org.mozilla.geckoview.GeckoView;
import org.mozilla.geckoview.PanZoomController;

/** Observes the gesture without intercepting page touches or dispatching any event twice. */
final class EverydayRefreshView extends GeckoView {
    private static final long MAX_GESTURE_MS = 1_600;
    private static final long APZ_RELEASE_GRACE_MS = 120;
    private static final float VERTICAL_BIAS = 1.65f;
    private final Supplier<Runnable> candidate;
    private final float threshold;
    private final int slop;
    private final AccessibilityManager accessibility;
    private Pending pending;

    private static final class Pending {
        final float left, top;
        final Runnable refresh;
        boolean engineAllows;
        long releasedAt = -1;
        Pending(float left, float top, Runnable refresh) {
            this.left = left;
            this.top = top;
            this.refresh = refresh;
        }
    }

    EverydayRefreshView(Context context, Supplier<Runnable> candidate) {
        super(context);
        this.candidate = candidate;
        slop = ViewConfiguration.get(context).getScaledTouchSlop();
        threshold = Math.max(slop * 4f, 72 * getResources().getDisplayMetrics().density);
        accessibility = context.getSystemService(AccessibilityManager.class);
    }

    void cancelRefreshGesture() {
        pending = null;
    }

    @Override public void onWindowFocusChanged(boolean hasWindowFocus) {
        if (!hasWindowFocus) cancelRefreshGesture();
        super.onWindowFocusChanged(hasWindowFocus);
    }

    private void refreshIfAllowed(Pending start) {
        if (pending != start || start.releasedAt < 0 || !start.engineAllows) return;
        // The affirmative answer must belong to this gesture and arrive promptly.
        if (SystemClock.uptimeMillis() - start.releasedAt > APZ_RELEASE_GRACE_MS) {
            cancelRefreshGesture();
            return;
        }
        // Reload only after Gecko has received ACTION_UP, and never after a new gesture.
        post(() -> {
            if (pending != start) return;
            cancelRefreshGesture();
            start.refresh.run();
        });
    }

    @Override public boolean onTouchEvent(MotionEvent event) {
        int action = event.getActionMasked();
        if (action == MotionEvent.ACTION_DOWN) {
            cancelRefreshGesture();
            Runnable refresh = event.getPointerCount() == 1
                    && event.getToolType(0) == MotionEvent.TOOL_TYPE_FINGER
                    && (accessibility == null || !accessibility.isTouchExplorationEnabled())
                    ? candidate.get() : null;
            if (refresh == null) return super.onTouchEvent(event);
            Pending start = new Pending(event.getX(), event.getY(), refresh);
            pending = start;
            // Gecko resolves the touch block asynchronously (including content/CSS effects).
            // A prompt result just after release is still for this same touch block.
            super.onTouchEventForDetailResult(event).accept(result -> {
                if (pending == start && result != null) {
                    final int kind = result.handledResult();
                    final int directions = result.scrollableDirections();
                    final boolean verticalOverscroll =
                            (result.overscrollDirections() & PanZoomController.OVERSCROLL_FLAG_VERTICAL) != 0;
                    // Gecko returns UNHANDLED for an ordinary root with no room to
                    // pan. Never accept UNHANDLED alone: require no scrollable
                    // directions and an affirmative vertical overscroll flag.
                    // Content-handled/ignored, CSS vetoes and nested scroll keep
                    // the default behavior; all document/gesture guards still apply.
                    start.engineAllows = verticalOverscroll
                            && ((kind == PanZoomController.INPUT_RESULT_HANDLED
                                    && (directions & PanZoomController.SCROLLABLE_FLAG_TOP) == 0)
                                || (kind == PanZoomController.INPUT_RESULT_UNHANDLED
                                    && directions == PanZoomController.SCROLLABLE_FLAG_NONE));
                    if (start.engineAllows) refreshIfAllowed(start);
                    else cancelRefreshGesture();
                }
            }, failure -> {
                if (pending == start) cancelRefreshGesture();
            });
            return true;
        }

        Pending start = pending;
        if (start == null) return super.onTouchEvent(event);
        float dx = Math.abs(event.getX() - start.left), dy = event.getY() - start.top;
        if (action == MotionEvent.ACTION_CANCEL || event.getPointerCount() != 1
                || action == MotionEvent.ACTION_POINTER_DOWN || action == MotionEvent.ACTION_POINTER_UP
                || event.getEventTime() - event.getDownTime() > MAX_GESTURE_MS
                || dy < -slop || (dx > slop && dy < VERTICAL_BIAS * dx)
                || (accessibility != null && accessibility.isTouchExplorationEnabled())) {
            cancelRefreshGesture();
            return super.onTouchEvent(event);
        }
        if (action == MotionEvent.ACTION_UP) {
            boolean deliberate = dy >= threshold && dy >= VERTICAL_BIAS * dx;
            if (!deliberate) cancelRefreshGesture();
            boolean handled = super.onTouchEvent(event);
            if (deliberate && pending == start) {
                start.releasedAt = event.getEventTime();
                if (start.engineAllows) {
                    // Preserve already-established eligibility even after a busy UI frame.
                    post(() -> {
                        if (pending != start) return;
                        cancelRefreshGesture();
                        start.refresh.run();
                    });
                } else {
                    postDelayed(() -> {
                        if (pending == start && !start.engineAllows) cancelRefreshGesture();
                    }, APZ_RELEASE_GRACE_MS);
                }
            }
            return handled;
        }
        return super.onTouchEvent(event);
    }
}
